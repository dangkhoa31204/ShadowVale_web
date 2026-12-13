using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShadowVale.API.Extensions;
using ShadowVale.BLL.Constants;
using ShadowVale.BLL.DTOs.Common;
using ShadowVale.BLL.DTOs.Content;
using ShadowVale.BLL.Interfaces;

namespace ShadowVale.API.Controllers;

// DI cấp IContentVersionService để controller chuyển yêu cầu sang ContentVersionService.
// Admin và Designer cùng đọc phiên bản. Mỗi thao tác ghi yêu cầu vai trò riêng ở cấp endpoint.
[ApiController]
[Route("api/content-versions")]
[Authorize(Roles = AppRoles.Admin + "," + AppRoles.Designer)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
public class ContentVersionsController(IContentVersionService service) : ControllerBase
{
    // Tim version theo trang thai va tu khoa.
    // Đọc Search, Status và tham số phân trang từ query string, rồi gọi SearchAsync để lấy metadata.
    [HttpGet]
    [EndpointSummary("GET /api/content-versions (ADMIN)")]
    [EndpointDescription("Available to both Admin and Designer. Lists version metadata with search, status filtering, and pagination.")]
    public async Task<ActionResult<PagedResult<ContentVersionDto>>> Search(
        [FromQuery] ContentVersionQuery query, CancellationToken ct) => Respond(await service.SearchAsync(query, ct));

    // Tra chi tiet version noi dung theo ID.
    // Lấy ID từ route và gọi GetByIdAsync để trả metadata, revision hiện tại và nội dung dựng từ snapshot.
    [HttpGet("{id:guid}")]
    [EndpointSummary("GET /api/content-versions/{id} (ADMIN)")]
    [EndpointDescription("Available to both Admin and Designer. Returns version metadata (including status and current revision) and the full content bundle, including weapon stats. Use this revision for validate/submit/review actions.")]
    public async Task<ActionResult<ContentVersionDetailsDto>> GetById(Guid id, CancellationToken ct) =>
        Respond(await service.GetByIdAsync(id, ct));

    // Tao ban nhap tu version nguon tuy chon.
    // Designer gửi metadata và ParentVersionId tùy chọn. CreateAsync nhận ID tác giả từ claim sub.
    // Khi tạo thành công, HTTP 201 trỏ về endpoint GetById của bản nháp mới.
    [HttpPost]
    [Authorize(Roles = AppRoles.Designer)]
    [EndpointSummary("POST /api/content-versions (DESIGNER)")]
    [EndpointDescription("Designer only. Creates an empty Draft or clones all content when parentVersionId is provided. Returns version metadata; weapon editing is a separate operation.")]
    public async Task<ActionResult<ContentVersionDto>> Create(CreateContentVersionRequest request, CancellationToken ct)
    {
        var version = await service.CreateAsync(request, User.GetUserId(), ct);
        if (version.Error is not null) return ErrorResponse(version.Error);
        return CreatedAtAction(nameof(GetById), new { id = version.Data!.Id }, version.Data);
    }

    // Tra khac biet giua hai version.
    // So sánh bản trong route với targetId bắt buộc từ query string qua CompareAsync.
    [HttpGet("{id:guid}/compare")]
    [EndpointSummary("GET /api/content-versions/{id}/compare (ADMIN)")]
    [EndpointDescription("Available to both Admin and Designer. Compares the source version identified by id with the target version identified by targetId; returns before/after differences.")]
    public async Task<ActionResult<ContentComparisonDto>> Compare(Guid id,
        [FromQuery, System.ComponentModel.DataAnnotations.Required] Guid? targetId,
        CancellationToken ct) => Respond(await service.CompareAsync(id, targetId.GetValueOrDefault(), ct));

    // Cap nhat metadata ban nhap.
    // Designer gửi metadata và revision hiện tại trong body. UpdateAsync chỉ sửa các trường metadata của Draft.
    [HttpPut("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    [EndpointSummary("PUT /api/content-versions/{id} (DESIGNER)")]
    [EndpointDescription("Designer only. Updates label, changelog, and schemaVersion only; requires Draft status and current revision. Does not update weapon stats.")]
    public async Task<ActionResult<ContentVersionDto>> Update(Guid id, UpdateContentVersionRequest request,
        CancellationToken ct) => Respond(await service.UpdateAsync(id, request, ct));

    // Kiem tra du lieu theo cac quy tac.
    // Designer gửi revision của Draft. ValidateAsync trả revision mới cùng lỗi chi tiết nếu kiểm tra thất bại.
    [HttpPost("{id:guid}/validate")]
    [Authorize(Roles = AppRoles.Designer)]
    [EndpointSummary("POST /api/content-versions/{id}/validate (DESIGNER)")]
    [EndpointDescription("Designer only. Validates the complete Draft snapshot and returns isValid, errors, and the incremented revision. Does not submit the version for review.")]
    public async Task<ActionResult<ContentValidationResultDto>> Validate(Guid id,
        ValidateContentVersionRequest request, CancellationToken ct) => Respond(await service.ValidateAsync(id, request, ct));

    // Chuyen ban nhap hop le sang cho duyet.
    // Designer gửi revision của Draft đã validate. SubmitAsync kiểm tra lại bundle trước khi chuyển sang InReview.
    [HttpPost("{id:guid}/submit")]
    [Authorize(Roles = AppRoles.Designer)]
    [EndpointSummary("POST /api/content-versions/{id}/submit (DESIGNER)")]
    [EndpointDescription("Designer only. Requires Draft status, the current revision, and an unchanged validated bundle/checksum. Revalidates the bundle, sets InReview and submittedAt, and returns the incremented revision. Submitted content is locked for editing.")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ContentVersionDto>> Submit(Guid id, SubmitContentVersionRequest request,
        CancellationToken ct) => Respond(await service.SubmitAsync(id, request, ct));

    // Luu tru ban nhap cua Designer.
    // Designer gửi revision trong body. DeleteAsync dùng claim sub để kiểm tra tác giả và trả HTTP 204 khi lưu trữ thành công.
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = AppRoles.Designer)]
    [EndpointSummary("DELETE /api/content-versions/{id} (DESIGNER)")]
    [EndpointDescription("Designer only. Soft-deletes a Draft by setting Archived; preserves its content. Requires the current revision.")]
    public async Task<IActionResult> Delete(Guid id, [FromBody] DeleteContentVersionRequest request,
        CancellationToken ct)
    {
        var result = await service.DeleteAsync(id, request, User.GetUserId(), ct);
        if (result.Error is not null) return ErrorResponse(result.Error);
        return NoContent();
    }
    // Duyet ban dang cho review.
    // Admin gửi revision và ghi chú tùy chọn. ApproveAsync nhận ID người duyệt từ claim sub.
    [HttpPost("{id:guid}/approve")]
    [Authorize(Roles = AppRoles.Admin)]
    [EndpointSummary("POST /api/content-versions/{id}/approve (ADMIN)")]
    [EndpointDescription("Approves an InReview version after checking its validated bundle; returns Approved status and the incremented revision.")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ContentVersionDto>> Approve(Guid id, ReviewContentVersionRequest request,
        CancellationToken ct) => Respond(await service.ApproveAsync(id, request, User.GetUserId(), ct));

    // Tra lai ban gui duyet kem ghi chu.
    // Admin gửi revision và ghi chú từ chối bắt buộc. RejectAsync nhận ID người duyệt từ claim sub.
    [HttpPost("{id:guid}/reject")]
    [Authorize(Roles = AppRoles.Admin)]
    [EndpointSummary("POST /api/content-versions/{id}/reject (ADMIN)")]
    [EndpointDescription("Rejects an InReview version with a required reviewNote; returns Rejected status and the incremented revision.")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ContentVersionDto>> Reject(Guid id, ReviewContentVersionRequest request,
        CancellationToken ct) => Respond(await service.RejectAsync(id, request, User.GetUserId(), ct));

    // Dua ban da duyet ve lai cho duyet.
    // Admin gửi revision và ghi chú tùy chọn khi lỡ tay Approve. Bản quay về InReview và mất thông tin duyệt cũ.
    [HttpPost("{id:guid}/return-to-review")]
    [Authorize(Roles = AppRoles.Admin)]
    [EndpointSummary("POST /api/content-versions/{id}/return-to-review (ADMIN)")]
    [EndpointDescription("Sends an Approved version back to InReview so it can be reviewed again; clears the approval and returns the incremented revision.")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ContentVersionDto>> ReturnToReview(Guid id, ReviewContentVersionRequest request,
        CancellationToken ct) => Respond(await service.ReturnToReviewAsync(id, request, ct));

    // Phat hanh ban da duoc duyet.
    // Admin gửi revision và lý do tùy chọn. PublishAsync nhận ID người phát hành từ claim sub.
    [HttpPost("{id:guid}/publish")]
    [Authorize(Roles = AppRoles.Admin)]
    [EndpointSummary("POST /api/content-versions/{id}/publish (ADMIN)")]
    [EndpointDescription("Publishes an Approved version, archives the previous Published version, and records publication history in one transaction.")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ContentVersionDto>> Publish(Guid id, PublishContentVersionRequest request,
        CancellationToken ct) => Respond(await service.PublishAsync(id, request, User.GetUserId(), ct));

    // Khoi phuc ban tung phat hanh.
    // ID trên route là bản Archived muốn đưa lên lại. RollbackAsync nhận revision, lý do bắt buộc và ID Admin.
    [HttpPost("{id:guid}/rollback")]
    [Authorize(Roles = AppRoles.Admin)]
    [EndpointSummary("POST /api/content-versions/{id}/rollback (ADMIN)")]
    [EndpointDescription("Puts a previously published (now Archived) version back live with a required reason, archives the current Published version, and records a Rollback entry in the publication history in one transaction.")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ContentVersionDto>> Rollback(Guid id, RollbackContentVersionRequest request,
        CancellationToken ct) => Respond(await service.RollbackAsync(id, request, User.GetUserId(), ct));

    // Tra file noi dung da duoc xac thuc.
    // Admin và Designer tải JSON đã lưu qua GetBundleAsync. Action trả nguyên chuỗi với kiểu application/json.
    [HttpGet("{id:guid}/bundle")]
    [EndpointSummary("GET /api/content-versions/{id}/bundle (DESIGNER)")]
    [EndpointDescription("Available to both Designer and Admin. Downloads the stored validated bundle, exactly what the game receives once the version is published. Returns 409 when the version has not been validated since its last edit.")]
    [ProducesResponseType<System.Text.Json.JsonElement>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetBundle(Guid id, CancellationToken ct)
    {
        var result = await service.GetBundleAsync(id, ct);
        return result.Error is not null ? ErrorResponse(result.Error) : Content(result.Data!, "application/json");
    }

    // Tra lich su publish va rollback.
    // Admin gửi bộ lọc ContentVersionId tùy chọn và thông tin phân trang cho SearchPublicationsAsync.
    [HttpGet("/api/content-publications")]
    [Authorize(Roles = AppRoles.Admin)]
    [EndpointSummary("GET /api/content-publications (ADMIN)")]
    [EndpointDescription("Lists publication history with optional contentVersionId filtering and pagination.")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResult<ContentPublicationDto>>> Publications(
        [FromQuery] ContentPublicationQuery query, CancellationToken ct) =>
        Respond(await service.SearchPublicationsAsync(query, ct));

    // Doi ket qua service thanh phan hoi HTTP.
    // Trả HTTP 200 với dữ liệu khi thành công hoặc chuyển ServiceError sang ErrorResponse.
    private ActionResult<T> Respond<T>(ServiceResult<T> result) =>
        result.Error is not null ? ErrorResponse(result.Error) : Ok(result.Data);

    // Doi loi nghiep vu thanh phan hoi HTTP.
    // Ánh xạ nhóm lỗi nghiệp vụ sang HTTP 400, 404 hoặc 409 và trả ProblemDetails kèm mã lỗi, traceId và lỗi theo trường nếu có.
    private ObjectResult ErrorResponse(ServiceError error)
    {
        var status = error.Kind switch
        {
            ServiceErrorKind.Validation => 400,
            ServiceErrorKind.NotFound => 404,
            _ => 409
        };
        var problem = new ProblemDetails
        {
            Status = status, Title = status switch { 400 => "Validation failed", 404 => "Not found", _ => "Conflict" },
            Detail = error.Message, Instance = Request.Path
        };
        problem.Extensions["code"] = error.Code;
        problem.Extensions["message"] = error.Message;
        problem.Extensions["traceId"] = HttpContext.TraceIdentifier;
        if (error.Errors is not null) problem.Extensions["errors"] = error.Errors;
        var response = new ObjectResult(problem) { StatusCode = status };
        response.ContentTypes.Add("application/problem+json");
        return response;
    }
}
