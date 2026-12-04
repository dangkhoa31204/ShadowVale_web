using System.Text.Json;
using ShadowVale.BLL.Exceptions;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.BLL.Services.Content;

// JSON columns (stats, nav graph, objectives...) arrive as JsonElement and are stored as their raw text
internal static class ContentJson
{
    // Chuyen JSON thanh JsonElement cho DTO.
    // Parse chuỗi JSON lưu trong entity và clone phần tử gốc để gán vào DTO phản hồi.
    public static JsonElement ToElement(string json) => JsonDocument.Parse(json).RootElement.Clone();

    // Chuan hoa gia tri truoc khi luu.
    // Missing / null -> fallback; wrong kind (e.g. an array where an object is expected) -> 400 on that field
    // Đọc JSON tùy chọn từ request. Giá trị thiếu hoặc null dùng mặc định, sai loại trả lỗi chỉ rõ trường.
    public static string Normalize(JsonElement? value, JsonValueKind expected, string field, string fallback)
    {
        if (value is null || value.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return fallback;
        if (value.Value.ValueKind != expected)
            throw new ValidationException(field, $"{field} must be a JSON {(expected == JsonValueKind.Object ? "object" : "array")}.");
        return value.Value.GetRawText();
    }

    // Doc hoac kiem tra gia tri JSON object.
    // Dùng cho các trường dạng object như Stats hoặc Layout. Mặc định lưu {} khi thiếu dữ liệu.
    public static string Object(JsonElement? value, string field) => Normalize(value, JsonValueKind.Object, field, "{}");
    // Doc hoac kiem tra gia tri JSON array.
    // Dùng cho các trường dạng mảng như XpCurve hoặc Objectives. Mặc định lưu [] khi thiếu dữ liệu.
    public static string Array(JsonElement? value, string field) => Normalize(value, JsonValueKind.Array, field, "[]");
}

// Turns the code a designer typed into the id of that row in the same version
internal static class ContentReferences
{
    // Doc ban ghi bat buoc theo ma.
    // Gọi IContentRepository.CodesAsync<T> để đọc cặp id và code của loại bản ghi T trong phiên bản trước khi tra mã.
    public static async Task<Guid> RequireAsync<T>(IContentRepository content, Guid versionId, string? code, string field, CancellationToken ct)
        where T : ContentEntity
    {
        var codes = await content.CodesAsync<T>(versionId, ct);
        return Require(codes, code, field);
    }

    // Kiem tra tham chieu bat buoc co ton tai.
    // Tìm đúng code trong bảng tra đã nạp của phiên bản. Trả Guid để gán khóa ngoại hoặc báo lỗi trường nếu không tìm thấy.
    public static Guid Require(Dictionary<Guid, string> codes, string? code, string field)
    {
        var match = codes.FirstOrDefault(c => c.Value == code);
        return match.Value is null
            ? throw new ValidationException(field, $"'{code}' does not exist in this content version.")
            : match.Key;
    }

    // Tra ma nghiep vu cua ID duoc tham chieu.
    // Đổi khóa ngoại khi dựng DTO. Trả null nếu id trống hoặc bảng tra thiếu id.
    public static string? CodeOf(Dictionary<Guid, string> codes, Guid? id) =>
        id is { } key && codes.TryGetValue(key, out var code) ? code : null;
}

// Gate for every content change: only a Draft (or a Rejected version, which goes back to Draft on its first edit) can change
// Các service biên tập dùng ContentEditor và IContentRepository trong cùng scope DI để giữ thay đổi bản ghi và phiên bản trong cùng lần lưu.
public class ContentEditor(IContentRepository content)
{
    // Yeu cau version phai ton tai.
    // Gọi VersionExistsAsync để kiểm tra ContentVersion theo id. Danh sách của một phiên bản tồn tại có thể rỗng.
    public async Task EnsureVersionExistsAsync(Guid versionId, CancellationToken ct)
    {
        if (!await content.VersionExistsAsync(versionId, ct))
            throw new NotFoundException("Content version", versionId);
    }

    // Kiem tra version cho phep chinh sua.
    // Marks the version as changed: the stored bundle no longer matches, and the revision (concurrency token) moves on
    // Đọc ContentVersion được EF theo dõi qua IContentRepository. Draft và Rejected được phép sửa, Rejected trở về Draft.
    // Tăng Revision và xóa bundle, checksum, thời điểm cùng lỗi kiểm tra cũ để lần gửi duyệt kế tiếp dùng dữ liệu mới.
    public async Task<ContentVersion> OpenForEditAsync(Guid versionId, CancellationToken ct)
    {
        var version = await content.GetVersionAsync(versionId, ct) ?? throw new NotFoundException("Content version", versionId);
        if (version.Status is not (ContentStatus.Draft or ContentStatus.Rejected))
            throw new ConflictException(
                $"Content version {version.VersionNo} is {version.Status} and can no longer be edited. Create a new version based on it instead.");

        version.Status = ContentStatus.Draft;
        version.Revision++;
        version.Bundle = null;
        version.BundleChecksum = null;
        version.ValidationErrors = null;
        version.ValidatedAt = null;
        return version;
    }

    // Luu thay doi va xu ly loi ghi.
    // Duplicate codes and bad references surface as 409/400 from the database; two editors saving at once as 409
    // Ghi các thay đổi qua IContentRepository.SaveChangesAsync. DatabaseErrors.GuardAsync ánh xạ lỗi ràng buộc và cạnh tranh khi ghi sang lỗi nghiệp vụ.
    public Task SaveAsync(CancellationToken ct) => DatabaseErrors.GuardAsync(() => content.SaveChangesAsync(ct));

    // Kiem tra ma chua duoc dung.
    // So code từ request với danh sách code cùng loại và phiên bản do service nạp. Trùng code gây lỗi Conflict (HTTP 409).
    public static void EnsureCodeFree(IEnumerable<string> existingCodes, string code, string what)
    {
        if (existingCodes.Contains(code))
            throw new ConflictException($"{what} code '{code}' is already used in this content version.");
    }

    // Chan xoa ban ghi dang duoc tham chieu.
    // Nhận danh sách nơi đang sử dụng từ repository. Nếu có tham chiếu, báo xung đột với tối đa năm ví dụ.
    public static void EnsureUnreferenced(List<string> references, string what, string code)
    {
        if (references.Count > 0)
            throw new ConflictException($"{what} '{code}' is still used by {string.Join(", ", references.Take(5))}" +
                                        (references.Count > 5 ? $" and {references.Count - 5} more" : "") + ". Remove those references first.");
    }
}
