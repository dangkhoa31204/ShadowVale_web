using ShadowVale.BLL.DTOs.Common;
using ShadowVale.BLL.DTOs.Content;

namespace ShadowVale.BLL.Interfaces;

// Controller nhận interface này qua DI. ContentVersionService dùng IContentVersionRepository cho danh sách, chi tiết, so sánh và quản lý vòng đời phiên bản.
public interface IContentVersionService
{
    Task<ServiceResult<ContentVersionDto>> SubmitAsync(Guid id, SubmitContentVersionRequest request, CancellationToken ct = default);
    Task<ServiceResult<ContentVersionDto>> ApproveAsync(Guid id, ReviewContentVersionRequest request, Guid actorId, CancellationToken ct = default);
    Task<ServiceResult<ContentVersionDto>> RejectAsync(Guid id, ReviewContentVersionRequest request, Guid actorId, CancellationToken ct = default);
    // Admin hoan tac mot lan duyet: dua ban Approved ve lai InReview.
    Task<ServiceResult<ContentVersionDto>> ReturnToReviewAsync(Guid id, ReviewContentVersionRequest request, CancellationToken ct = default);
    Task<ServiceResult<ContentVersionDto>> PublishAsync(Guid id, PublishContentVersionRequest request, Guid actorId, CancellationToken ct = default);
    Task<ServiceResult<ContentVersionDto>> RollbackAsync(Guid id, RollbackContentVersionRequest request, Guid actorId, CancellationToken ct = default);
    // The validated bundle as stored, i.e. what the game would download once this version is published
    Task<ServiceResult<string>> GetBundleAsync(Guid id, CancellationToken ct = default);
    Task<ServiceResult<PagedResult<ContentPublicationDto>>> SearchPublicationsAsync(ContentPublicationQuery query, CancellationToken ct = default);
    Task<ServiceResult<bool>> DeleteAsync(Guid id, DeleteContentVersionRequest request, Guid actorId, CancellationToken ct = default);
    Task<ServiceResult<PagedResult<ContentVersionDto>>> SearchAsync(ContentVersionQuery query, CancellationToken ct = default);
    Task<ServiceResult<ContentVersionDetailsDto>> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<ServiceResult<ContentComparisonDto>> CompareAsync(Guid id, Guid targetId, CancellationToken ct = default);
    Task<ServiceResult<ContentVersionDto>> CreateAsync(CreateContentVersionRequest request, Guid actorId, CancellationToken ct = default);
    Task<ServiceResult<ContentVersionDto>> UpdateAsync(Guid id, UpdateContentVersionRequest request, CancellationToken ct = default);
    Task<ServiceResult<ContentValidationResultDto>> ValidateAsync(Guid id, ValidateContentVersionRequest request, CancellationToken ct = default);
}
