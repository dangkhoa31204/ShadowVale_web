using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ShadowVale.BLL.DTOs.Common;
using ShadowVale.BLL.DTOs.Content;
using ShadowVale.BLL.Interfaces;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.BLL.Services;

// Quan ly trang thai version va goi noi dung cho game.
// Service triển khai IContentVersionService và được controller gọi qua DI.
// IContentVersionRepository được DI ánh xạ sang ContentVersionRepository, kế thừa GenericRepository<ContentVersion>.
// Repository đọc và ghi các entity phiên bản qua ShadowValeDbContext. Validator kiểm tra JSON, TimeProvider cung cấp giờ UTC.
public class ContentVersionService(IContentVersionRepository versions, IContentBundleValidator validator,
    TimeProvider time) : IContentVersionService
{
    // Chuyen ban nhap hop le sang cho duyet.
    // Đọc bản Draft với revision hiện tại, đối chiếu bundle đã validate rồi ghi InReview, mốc gửi duyệt và revision mới.
    // Các trường đánh giá cũ được xóa trước khi lưu qua repository.
    public async Task<ServiceResult<ContentVersionDto>> SubmitAsync(Guid id, SubmitContentVersionRequest request,
        CancellationToken ct = default)
    {
        var editable = await FindEditableAsync(id, request.Revision, ct);
        if (editable.Error is not null) return editable.Error;
        var version = editable.Data!;
        // Kiem tra lai goi noi dung truoc khi gui duyet.
        var error = await CheckReviewBundleAsync(version, ct);
        if (error is not null) return error;
        version.Status = ContentStatus.InReview;
        version.SubmittedAt = time.GetUtcNow().UtcDateTime;
        version.ReviewedById = null;
        version.ReviewedAt = null;
        version.ReviewNote = null;
        version.Revision++;
        var saveError = await SaveAsync(ct);
        return saveError is not null ? saveError : ToDto(version);
    }

    // Duyet ban dang cho review.
    // Chuyển yêu cầu của Admin sang ReviewAsync với nhánh duyệt, có kiểm tra bundle trước khi ghi Approved.
    public Task<ServiceResult<ContentVersionDto>> ApproveAsync(Guid id, ReviewContentVersionRequest request,
        Guid actorId, CancellationToken ct = default) => ReviewAsync(id, request, actorId, true, ct);

    // Tra lai ban dang cho review.
    // Chuyển yêu cầu và ghi chú bắt buộc sang ReviewAsync với nhánh từ chối để ghi Rejected.
    public Task<ServiceResult<ContentVersionDto>> RejectAsync(Guid id, ReviewContentVersionRequest request,
        Guid actorId, CancellationToken ct = default) => ReviewAsync(id, request, actorId, false, ct);

    // Dua ban da duyet ve lai cho duyet.
    // Dùng khi Admin lỡ tay Approve: chỉ nhận bản Approved đúng revision, xóa thông tin duyệt để bản đó không publish được nữa.
    // Bundle đã validate được giữ nguyên nên Admin có thể duyệt lại hoặc trả về cho Designer như một bản InReview bình thường.
    public async Task<ServiceResult<ContentVersionDto>> ReturnToReviewAsync(Guid id, ReviewContentVersionRequest request,
        CancellationToken ct = default)
    {
        if (request.ReviewNote?.Length > 2000)
            return Invalid("ReviewNote", "Review notes must not exceed 2000 characters.");
        var result = await FindInStatusAsync(id, request.Revision, ContentStatus.Approved, ct);
        if (result.Error is not null) return result.Error;
        var version = result.Data!;
        version.Status = ContentStatus.InReview;
        version.ReviewedById = null;
        version.ReviewedAt = null;
        version.ReviewNote = string.IsNullOrWhiteSpace(request.ReviewNote) ? null : request.ReviewNote.Trim();
        version.Revision++;
        var saveError = await SaveAsync(ct);
        return saveError is not null ? saveError : ToDto(version);
    }

    // Kiem tra revision va ghi ket qua duyet.
    // Đọc phiên bản InReview qua repository. Ghi chú tối đa 2.000 ký tự và bắt buộc khi từ chối.
    // Ghi ID Admin từ controller, thời điểm UTC, ghi chú đã trim và revision mới cùng kết quả duyệt.
    private async Task<ServiceResult<ContentVersionDto>> ReviewAsync(Guid id, ReviewContentVersionRequest request,
        Guid actorId, bool approve, CancellationToken ct)
    {
        if (request.ReviewNote?.Length > 2000 || (!approve && string.IsNullOrWhiteSpace(request.ReviewNote)))
            return Invalid("ReviewNote", "Reject requires a review note; notes must not exceed 2000 characters.");
        var result = await FindInStatusAsync(id, request.Revision, ContentStatus.InReview, ct);
        if (result.Error is not null) return result.Error;
        var version = result.Data!;
        if (approve)
        {
            var error = await CheckReviewBundleAsync(version, ct);
            if (error is not null) return error;
        }
        version.Status = approve ? ContentStatus.Approved : ContentStatus.Rejected;
        version.ReviewedById = actorId;
        version.ReviewedAt = time.GetUtcNow().UtcDateTime;
        version.ReviewNote = request.ReviewNote?.Trim();
        version.Revision++;
        var saveError = await SaveAsync(ct);
        return saveError is not null ? saveError : ToDto(version);
    }

    // Phat hanh ban da duoc Admin duyet.
    // Đọc bản Approved đúng revision, đối chiếu bundle và xác nhận có thông tin Admin đã duyệt.
    // Gọi IContentVersionRepository.PublishAsync để thay bản đang chạy và ghi lịch sử. Xung đột ghi trả lỗi revision.
    public async Task<ServiceResult<ContentVersionDto>> PublishAsync(Guid id, PublishContentVersionRequest request,
        Guid actorId, CancellationToken ct = default)
    {
        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length > 500)
            return Invalid("Reason", "A publication note can have at most 500 characters.");
        var result = await FindInStatusAsync(id, request.Revision, ContentStatus.Approved, ct);
        if (result.Error is not null) return result.Error;
        var version = result.Data!;
        var error = await CheckReviewBundleAsync(version, ct);
        if (error is not null) return error;
        if (version.ReviewedById is null || version.ReviewedAt is null)
            return new ServiceError(ServiceErrorKind.Conflict, "CONTENT_VERSION_NOT_REVIEWED", "An Admin approval is required before publishing.");
        try
        {
            // Ghi phat hanh, ban cu va lich su trong cung giao dich.
            await versions.PublishAsync(version, actorId, reason, time.GetUtcNow().UtcDateTime, ct);
        }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        return ToDto(version);
    }

    // Tim va phan trang lich su phat hanh.
    // Sau khi kiểm tra phân trang, lấy lịch sử từ IContentVersionRepository.SearchPublicationsAsync.
    // DTO chứa hành động publish hoặc rollback, phiên bản cũ và mới, lý do và tên người thao tác nếu có.
    public async Task<ServiceResult<PagedResult<ContentPublicationDto>>> SearchPublicationsAsync(
        ContentPublicationQuery query, CancellationToken ct = default)
    {
        if (query.Page is < 1 or > 1000000 || query.PageSize is < 1 or > 100)
            return Invalid("Page", "Invalid pagination.");
        var (items, total) = await versions.SearchPublicationsAsync(query.ContentVersionId, query.Page, query.PageSize, ct);
        return new PagedResult<ContentPublicationDto>(items.Select(h => new ContentPublicationDto(h.Id,
            h.ContentVersionId, h.PreviousVersionId, h.Action.ToString(), h.ActorId, h.Reason, h.CreatedAt,
            h.ContentVersion?.VersionNo, h.ContentVersion?.Label, h.PreviousVersion?.VersionNo, h.Actor?.Username)).ToArray(),
            query.Page, query.PageSize, total);
    }

    // Phat hanh lai mot ban cu.
    // Yêu cầu lý do từ 1 đến 500 ký tự, trạng thái Archived, revision khớp và dữ liệu phát hành trước đó.
    // IContentVersionRepository.RollbackAsync đưa bản cũ lên lại và lưu lịch sử cùng giao dịch.
    public async Task<ServiceResult<ContentVersionDto>> RollbackAsync(Guid id, RollbackContentVersionRequest request,
        Guid actorId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 500)
            return Invalid("Reason", "A rollback reason of 1-500 characters is required.");
        var result = await FindInStatusAsync(id, request.Revision, ContentStatus.Archived, ct);
        if (result.Error is not null) return result.Error;
        var version = result.Data!;
        // Chi khoi phuc goi da tung phat hanh.
        if (version.PublishedAt is null || version.Bundle is null || version.BundleChecksum is null)
            return new ServiceError(ServiceErrorKind.Conflict, "CONTENT_VERSION_NEVER_PUBLISHED",
                "Only a version that was published before can be rolled back to.");
        try
        {
            await versions.RollbackAsync(version, actorId, request.Reason.Trim(), time.GetUtcNow().UtcDateTime, ct);
        }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        return ToDto(version);
    }

    // Tra goi noi dung da qua kiem tra.
    // Đọc ContentVersion theo ID qua repository và trả chuỗi Bundle đã lưu khi đã có mốc validate.
    // Thiếu phiên bản trả lỗi không tìm thấy. Thiếu bundle hoặc mốc validate trả lỗi xung đột.
    public async Task<ServiceResult<string>> GetBundleAsync(Guid id, CancellationToken ct = default)
    {
        var version = await versions.GetByIdAsync(id, ct);
        if (version is null) return Missing(id);
        if (version.ValidatedAt is null || version.Bundle is null)
            return new ServiceError(ServiceErrorKind.Conflict, "CONTENT_VERSION_NOT_VALIDATED",
                "This version has no validated bundle. Validate it first; every content edit clears the bundle.");
        return version.Bundle;
    }

    // Tim version dung trang thai va revision.
    // Dùng GetByIdAsync kế thừa từ GenericRepository để lấy entity được EF theo dõi.
    // Duyệt, phát hành và rollback dùng hàm này để kiểm tra revision và trạng thái yêu cầu trước khi ghi.
    private async Task<ServiceResult<ContentVersion>> FindInStatusAsync(Guid id, long? revision,
        ContentStatus expected, CancellationToken ct)
    {
        if (revision is null or < 0) return Invalid("Revision", "Revision is required and cannot be negative.");
        var version = await versions.GetByIdAsync(id, ct);
        if (version is null) return Missing(id);
        if (version.Revision != revision || version.Revision == long.MaxValue) return Changed();
        if (version.Status != expected)
            return new ServiceError(ServiceErrorKind.Conflict, "CONTENT_VERSION_INVALID_STATUS", $"This action requires status {expected}.");
        return version;
    }

    // Doi checksum va xac minh noi dung duyet.
    // Tải lại snapshot từ repository và đối chiếu revision, trạng thái với entity chuẩn bị ghi.
    // Chuẩn hóa Bundle đã lưu, so SHA-256 và so nội dung với JSON dựng lại từ các bảng con hiện tại.
    // Chạy lại validator và kiểm tra khóa ngoại trong snapshot, gom lỗi theo đường dẫn để trả cho controller.
    private async Task<ServiceError?> CheckReviewBundleAsync(ContentVersion version, CancellationToken ct)
    {
        var snapshot = await versions.GetSnapshotAsync(version.Id, ct);
        if (snapshot is null) return Missing(version.Id);
        if (snapshot.Revision != version.Revision || snapshot.Status != version.Status) return Changed();
        if (version.ValidatedAt is null || version.Bundle is null || version.BundleChecksum is null)
            return Invalid("Bundle", "A validated bundle and checksum are required.");
        JsonObject? bundle;
        try { bundle = JsonNode.Parse(version.Bundle) as JsonObject; }
        catch (JsonException) { return Invalid("Bundle", "The stored bundle is not valid JSON."); }
        if (bundle is null) return Invalid("Bundle", "The stored bundle must be a JSON object.");
        // Chuan hoa JSON truoc khi doi checksum.
        var canonical = CanonicalJson(bundle);
        var checksum = BundleChecksum(canonical);
        if (checksum != version.BundleChecksum || canonical != CanonicalJson(ContentBundleBuilder.Build(snapshot)))
            return Invalid("Bundle", "The bundle no longer matches the validated content. Validate and submit it again.");
        var errors = validator.Validate(bundle).Concat(ReferenceErrors(snapshot)).Distinct().ToArray();
        return errors.Length == 0 ? null : new ServiceError(ServiceErrorKind.Validation, "CONTENT_BUNDLE_INVALID",
            "The content bundle failed validation.", errors.GroupBy(e => e.Path)
                .ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray()));
    }

    // Tim va phan trang danh sach version.
    // Chuyển tên trạng thái hợp lệ từ query thành ContentStatus và kiểm tra phân trang.
    // Repository lọc ContentVersions theo nhãn và trạng thái, rồi service chỉ ánh xạ metadata sang DTO.
    public async Task<ServiceResult<PagedResult<ContentVersionDto>>> SearchAsync(ContentVersionQuery query, CancellationToken ct = default)
    {
        ContentStatus? status = null;
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            if (!Enum.TryParse<ContentStatus>(query.Status, true, out var parsed) ||
                !Enum.IsDefined(parsed) || !Enum.GetNames<ContentStatus>().Any(n => n.Equals(query.Status, StringComparison.OrdinalIgnoreCase)))
                return Invalid("Status", "Unknown content status.");
            status = parsed;
        }
        if (query.Page is < 1 or > 1000000 || query.PageSize is < 1 or > 100)
            return Invalid("Page", "Invalid pagination.");
        var (items, total) = await versions.SearchAsync(query.Search, status, query.Page, query.PageSize, ct);
        return new PagedResult<ContentVersionDto>(items.Select(ToDto).ToArray(), query.Page, query.PageSize, total);
    }

    // Tai metadata va noi dung cua version.
    // GetSnapshotAsync đọc metadata và các entity con cùng phiên bản từ cơ sở dữ liệu.
    // ContentBundleBuilder dựng JSON hiện tại cho trang xem chi tiết. GetBundleAsync đọc JSON đã validate được lưu riêng.
    public async Task<ServiceResult<ContentVersionDetailsDto>> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var version = await versions.GetSnapshotAsync(id, ct);
        if (version is null) return Missing(id);
        return new ContentVersionDetailsDto(ToDto(version), JsonSerializer.SerializeToElement(ContentBundleBuilder.Build(version)));
    }

    // Tao ban nhap va sao chep version nguon.
    // Tạo ContentVersion từ metadata trong body và ID Designer. Có ParentVersionId thì tải snapshot nguồn để sao chép.
    // AddAsync theo dõi phiên bản mới, AddContent thêm các entity đã sao chép, SaveAsync ghi cùng đợt.
    public async Task<ServiceResult<ContentVersionDto>> CreateAsync(CreateContentVersionRequest request, Guid actorId, CancellationToken ct = default)
    {
        var metadataError = CheckMetadata(request.Label, request.SchemaVersion);
        if (metadataError is not null) return metadataError;
        var label = request.Label.Trim();
        var version = new ContentVersion
        {
            Label = label, Changelog = request.Changelog?.Trim(), AuthoredById = actorId,
            SchemaVersion = request.SchemaVersion, ParentVersionId = request.ParentVersionId
        };
        IReadOnlyList<BaseEntity> content = [];
        if (request.ParentVersionId.HasValue)
        {
            var source = await versions.GetSnapshotAsync(request.ParentVersionId.Value, ct);
            if (source is null) return Missing(request.ParentVersionId.Value);
            var cloned = CloneContent(source, version);
            if (cloned.Error is not null) return cloned.Error;
            content = cloned.Data!;
        }
        await versions.AddAsync(version, ct);
        versions.AddContent(content);
        var saveError = await SaveAsync(ct);
        if (saveError is not null) return saveError;
        return ToDto(version);
    }

    // Tinh khac biet giua hai version.
    // Đọc chi tiết từng ID qua GetByIdAsync và dùng ContentBundleComparison để tính khác biệt trước và sau.
    // Nếu hai ID trùng nhau thì dùng chung kết quả đọc. DTO trả cả revision của mỗi bản.
    public async Task<ServiceResult<ContentComparisonDto>> CompareAsync(Guid id, Guid targetId, CancellationToken ct = default)
    {
        if (id == Guid.Empty) return Invalid("id", "A non-empty source content version ID is required.");
        if (targetId == Guid.Empty) return Invalid("targetId", "A non-empty target content version ID is required for comparison.");
        var sourceResult = await GetByIdAsync(id, ct);
        if (sourceResult.Error is not null) return sourceResult.Error;
        var targetResult = id == targetId ? sourceResult : await GetByIdAsync(targetId, ct);
        if (targetResult.Error is not null) return targetResult.Error;
        var source = sourceResult.Data!;
        var target = targetResult.Data!;
        return new ContentComparisonDto(id, source.Version.Revision, targetId, target.Version.Revision,
            ContentBundleComparison.Compare(JsonNode.Parse(source.Bundle.GetRawText())!.AsObject(),
                JsonNode.Parse(target.Bundle.GetRawText())!.AsObject()));
    }

    // Cap nhat metadata va xoa ket qua kiem tra cu.
    // Đọc bản Draft đúng revision qua repository, cập nhật nhãn, changelog và schema rồi tăng revision.
    // Xóa Bundle, BundleChecksum, ValidationErrors và ValidatedAt để phép kiểm tra sau dùng metadata mới.
    public async Task<ServiceResult<ContentVersionDto>> UpdateAsync(Guid id, UpdateContentVersionRequest request, CancellationToken ct = default)
    {
        var metadataError = CheckMetadata(request.Label, request.SchemaVersion);
        if (metadataError is not null) return metadataError;
        var label = request.Label.Trim();
        var editable = await FindEditableAsync(id, request.Revision, ct);
        if (editable.Error is not null) return editable.Error;
        var version = editable.Data!;
        version.Label = label;
        version.Changelog = request.Changelog?.Trim();
        version.SchemaVersion = request.SchemaVersion;
        version.Revision++;
        version.Bundle = null;
        version.BundleChecksum = null;
        version.ValidationErrors = null;
        version.ValidatedAt = null;
        var saveError = await SaveAsync(ct);
        if (saveError is not null) return saveError;
        return ToDto(version);
    }

    // Kiem tra noi dung va tao goi kem checksum.
    // Đọc bản Draft và snapshot cùng revision từ repository, dựng JSON rồi kiểm tra schema và tham chiếu giữa các bản ghi.
    // Ghi lại lỗi, thời điểm kiểm tra và revision mới. Chỉ lưu JSON chuẩn hóa và SHA-256 khi không có lỗi.
    public async Task<ServiceResult<ContentValidationResultDto>> ValidateAsync(Guid id, ValidateContentVersionRequest request, CancellationToken ct = default)
    {
        var editable = await FindEditableAsync(id, request.Revision, ct);
        if (editable.Error is not null) return editable.Error;
        var version = editable.Data!;
        var snapshot = await versions.GetSnapshotAsync(id, ct);
        if (snapshot is null) return Missing(id);
        if (snapshot.Revision != version.Revision) return Changed();
        var bundle = ContentBundleBuilder.Build(snapshot);
        var errors = validator.Validate(bundle).Concat(ReferenceErrors(snapshot)).Distinct().ToArray();
        var validatedAt = time.GetUtcNow().UtcDateTime;
        version.Revision++;
        version.ValidatedAt = validatedAt;
        version.ValidationErrors = JsonSerializer.Serialize(errors, JsonSerializerOptions.Web);
        version.Bundle = errors.Length == 0 ? CanonicalJson(bundle) : null;
        version.BundleChecksum = version.Bundle is null ? null : BundleChecksum(version.Bundle);
        var saveError = await SaveAsync(ct);
        if (saveError is not null) return saveError;
        return new ContentValidationResultDto(id, version.Revision, errors.Length == 0, validatedAt, version.BundleChecksum, errors);
    }

    // Kiem tra ban nhap va revision truoc khi ghi.
    // Tải entity qua GetByIdAsync để sửa hoặc validate. Chỉ trạng thái Draft và revision khớp mới đi tiếp.
    private async Task<ServiceResult<ContentVersion>> FindEditableAsync(Guid id, long? revision, CancellationToken ct)
    {
        if (revision == null || revision < 0) return Invalid("Revision", "Revision is required and cannot be negative.");
        var version = await versions.GetByIdAsync(id, ct);
        if (version is null) return Missing(id);
        if (version.Status != ContentStatus.Draft)
            return new ServiceError(ServiceErrorKind.Conflict, "CONTENT_VERSION_NOT_DRAFT", "Only Draft content versions can be changed, deleted or validated.");
        if (version.Revision != revision || version.Revision == long.MaxValue) return Changed();
        return version;
    }

    // Luu tru ban nhap cua chinh tac gia.
    // Chỉ tác giả được lưu trữ bản Draft đúng revision. ID người gọi đến từ controller.
    // Ghi Archived, thời điểm lưu trữ và revision mới trên ContentVersion. Các bản ghi nội dung vẫn được giữ.
    public async Task<ServiceResult<bool>> DeleteAsync(Guid id, DeleteContentVersionRequest request, Guid actorId, CancellationToken ct = default)
    {
        var editable = await FindEditableAsync(id, request.Revision, ct);
        if (editable.Error is not null) return editable.Error;
        var version = editable.Data!;
        // Khi xoa, van giu so version va noi dung.
        if (version.AuthoredById != actorId) return Missing(id);
        version.Status = ContentStatus.Archived;
        version.ArchivedAt = time.GetUtcNow().UtcDateTime;
        version.Revision++;
        var saveError = await SaveAsync(ct);
        if (saveError is not null) return saveError;
        return true;
    }

    // Luu du lieu va tra loi khi trung lan ghi.
    // Gọi SaveChangesAsync của repository dùng chung DbContext để ghi các entity đang được theo dõi.
    // EF dùng Revision làm concurrency token. Nếu ghi xung đột, service trả lỗi CONTENT_VERSION_CHANGED.
    private async Task<ServiceError?> SaveAsync(CancellationToken ct)
    {
        try { await versions.SaveChangesAsync(ct); return null; }
        catch (DbUpdateConcurrencyException) { return Changed(); }
    }

    // Tao loi xung dot revision.
    // Mã CONTENT_VERSION_CHANGED báo client tải lại revision hiện tại trước khi thử lại.
    private static ServiceError Changed() => new(ServiceErrorKind.Conflict, "CONTENT_VERSION_CHANGED",
        "The content version changed. Reload it and retry with the latest revision.");
    // Tao loi khong tim thay version.
    // Đính kèm ID phiên bản vào thông báo CONTENT_VERSION_NOT_FOUND để controller trả HTTP 404.
    private static ServiceError Missing(Guid id) => new(ServiceErrorKind.NotFound, "CONTENT_VERSION_NOT_FOUND",
        $"ContentVersion '{id}' was not found.");
    // Tao loi kiem tra theo truong.
    // Đưa tên trường và thông báo vào ServiceError để controller trả chi tiết theo trường với HTTP 400.
    private static ServiceError Invalid(string field, string message) => new(ServiceErrorKind.Validation,
        "VALIDATION_FAILED", "One or more validation errors occurred.", new Dictionary<string, string[]> { [field] = [message] });
    // Kiem tra ten va schema version.
    // Dùng khi tạo hoặc sửa phiên bản. Nhãn sau khi trim phải dài 1 đến 200 ký tự và SchemaVersion phải là 1.0.
    private static ServiceError? CheckMetadata(string label, string schemaVersion)
    {
        if (string.IsNullOrWhiteSpace(label) || label.Trim().Length > 200)
            return Invalid("Label", "Label must contain 1-200 non-blank characters.");
        if (schemaVersion != "1.0") return Invalid("SchemaVersion", "Only schema version 1.0 is supported.");
        return null;
    }

    // Tim tham chieu noi dung khong hop le.
    // Tạo tập ID từ phiên bản cùng các entity con đã tải. Kiểm tra các trường Guid tham chiếu có tồn tại trong tập này.
    // Lỗi giữ đường dẫn đến loại entity, ID bản ghi và trường tham chiếu.
    private static IEnumerable<ContentValidationIssue> ReferenceErrors(ContentVersion version)
    {
        var rows = ContentBundleBuilder.ContentRows(version).ToArray();
        var ids = rows.Select(r => r.Id).Append(version.Id).ToHashSet();
        foreach (var row in rows)
            foreach (var property in row.GetType().GetProperties().Where(p => p.Name != nameof(BaseEntity.Id)
                && (p.PropertyType == typeof(Guid) || p.PropertyType == typeof(Guid?))))
                if (property.GetValue(row) is Guid id && !ids.Contains(id))
                    yield return new($"/{JsonNamingPolicy.SnakeCaseLower.ConvertName(row.GetType().Name)}/{row.Id}/{property.Name}",
                        "Reference belongs to another content version or is missing.");
    }

    // Chuyen version sang du lieu tra ve.
    // Ánh xạ entity sang metadata API và giải tuần tự ValidationErrors đã lưu thành danh sách lỗi.
    private static ContentVersionDto ToDto(ContentVersion v) => new(v.Id, v.VersionNo, v.Label, v.Changelog,
        v.ParentVersionId, v.Status.ToString(), v.Revision, v.SchemaVersion, v.AuthoredById,
        v.CreatedAt, v.UpdatedAt, v.ValidatedAt, v.BundleChecksum,
        v.ValidationErrors == null ? [] : JsonSerializer.Deserialize<ContentValidationIssue[]>(v.ValidationErrors, JsonSerializerOptions.Web) ?? [],
        v.SubmittedAt, v.ReviewedById, v.ReviewedAt, v.ReviewNote, v.PublishedById, v.PublishedAt);

    // Sao chep ban ghi, cap ID moi va doi khoa ngoai.
    // Duyệt các entity trong snapshot nguồn, cấp GUID mới rồi ánh xạ khóa ngoại sang ID của bản đích.
    // Sao chép giá trị và danh sách chuỗi, để timestamp của bản sao được tạo mới. Tham chiếu ngoài snapshot trả lỗi.
    private static ServiceResult<IReadOnlyList<BaseEntity>> CloneContent(ContentVersion source, ContentVersion target)
    {
        // Cap ID truoc khi sao chep tham chieu.
        var rows = ContentBundleBuilder.ContentRows(source).ToArray();
        var ids = rows.ToDictionary(r => r.Id, _ => Guid.CreateVersion7());
        ids.Add(source.Id, target.Id);
        var copies = new List<BaseEntity>();
        foreach (var row in rows)
        {
            var copy = (BaseEntity)Activator.CreateInstance(row.GetType())!;
            foreach (var property in row.GetType().GetProperties())
            {
                if (property.Name is nameof(BaseEntity.CreatedAt) or nameof(BaseEntity.UpdatedAt)) continue;
                if (property.PropertyType == typeof(Guid) || property.PropertyType == typeof(Guid?))
                {
                    var value = (Guid?)property.GetValue(row);
                    if (value == null) property.SetValue(copy, null);
                    else if (ids.TryGetValue(value.Value, out var remapped)) property.SetValue(copy, remapped);
                    else return Invalid("ParentVersionId", "Source content contains a reference to another content version.");
                }
                else if (property.PropertyType.IsValueType || property.PropertyType == typeof(string))
                    property.SetValue(copy, property.GetValue(row));
                else if (property.PropertyType == typeof(List<string>))
                    property.SetValue(copy, new List<string>((List<string>)property.GetValue(row)!));
            }
            copies.Add(copy);
        }
        return copies;
    }

    // Tinh SHA-256 cua noi dung da chuan hoa.
    // Băm chuỗi JSON chuẩn hóa bằng SHA-256 trên dữ liệu UTF-8 và trả chuỗi hex chữ thường.
    private static string BundleChecksum(string canonicalBundle) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalBundle)));

    // Chuan hoa JSON de doi chieu on dinh.
    // Sắp thuộc tính object theo tên, giữ thứ tự phần tử mảng và chuẩn hóa dạng số theo InvariantCulture để đối chiếu ổn định.
    public static string CanonicalJson(JsonNode? node) => node switch
    {
        JsonObject obj => "{" + string.Join(",", obj.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => JsonSerializer.Serialize(p.Key) + ":" + CanonicalJson(p.Value))) + "}",
        JsonArray array => "[" + string.Join(",", array.Select(CanonicalJson)) + "]",
        null => "null",
        JsonValue value when JsonSerializer.SerializeToElement(value) is { ValueKind: JsonValueKind.Number } number
            && number.TryGetDecimal(out var numeric) => numeric.ToString("G29", CultureInfo.InvariantCulture),
        _ => node.ToJsonString()
    };
}
