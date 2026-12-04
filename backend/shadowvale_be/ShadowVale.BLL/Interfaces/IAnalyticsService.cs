using ShadowVale.BLL.DTOs.Analytics;

namespace ShadowVale.BLL.Interfaces;

// Hợp đồng AnalyticsController gọi qua DI, do AnalyticsService triển khai. Các hàm báo cáo trả DTO,
// PrepareExportAsync trả tên tệp và hàm ghi để controller truyền luồng phản hồi vào sau khi kiểm tra.
public interface IAnalyticsService
{
    Task<IReadOnlyList<AnalyticsContentVersionDto>> GetContentVersionsAsync(CancellationToken ct = default);
    Task<OverviewDto> GetOverviewAsync(AnalyticsQuery query, CancellationToken ct = default);
    Task<HeatmapDto> GetHeatmapAsync(HeatmapQuery query, CancellationToken ct = default);
    Task<FunnelDto> GetFunnelAsync(AnalyticsQuery query, CancellationToken ct = default);
    Task<WeaponUsageDto> GetWeaponsAsync(AnalyticsQuery query, CancellationToken ct = default);
    Task<PlaystyleDto> GetPlaystyleAsync(AnalyticsQuery query, CancellationToken ct = default);
    Task<VersionComparisonDto> CompareVersionsAsync(VersionCompareQuery query, CancellationToken ct = default);
    Task<IReadOnlyList<AiComparisonRowDto>> GetAiComparisonAsync(AiComparisonQuery query, CancellationToken ct = default);
    Task<IReadOnlyList<ScalabilityRowDto>> GetScalabilityAsync(AnalyticsQuery query, CancellationToken ct = default);

    // Validates first (errors still become ProblemDetails), then returns a writer that streams the CSV
    Task<CsvExport> PrepareExportAsync(string dataset, AnalyticsQuery query, CancellationToken ct = default);
}
