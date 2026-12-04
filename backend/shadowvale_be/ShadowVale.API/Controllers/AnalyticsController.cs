using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using ShadowVale.BLL.Constants;
using ShadowVale.BLL.DTOs.Analytics;
using ShadowVale.BLL.Interfaces;

namespace ShadowVale.API.Controllers;

// Dashboards are readable by every role; raw data export only by Admins and Analysts
// ASP.NET Core cấp IAnalyticsService (AnalyticsService) qua DI. Admin, Analyst và Designer đều xem được báo cáo.
// Endpoint xuất CSV cấp quyền cho Admin và Analyst. Controller chuyển bộ lọc từ HTTP sang service.
[ApiController]
[Route("api/analytics")]
[Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Analyst},{AppRoles.Designer}")]
public class AnalyticsController(IAnalyticsService analytics) : ControllerBase
{
    // Tra cac ban Published dung cho bo loc.
    // Published content versions for the version filters (Analysts cannot read /api/content-versions)
    // Gọi GetContentVersionsAsync để trả HTTP 200 kèm danh sách phiên bản từng phát hành, gồm cả bản lưu trữ.
    [HttpGet("content-versions")]
    public async Task<ActionResult<IReadOnlyList<AnalyticsContentVersionDto>>> ContentVersions(CancellationToken ct) =>
        Ok(await analytics.GetContentVersionsAsync(ct));

    // Tra chi so tong quan cua phien.
    // Nhận bộ lọc từ query string. GetOverviewAsync trả số phiên, số người chơi, kết quả và số phiên theo ngày.
    [HttpGet("overview")]
    public async Task<ActionResult<OverviewDto>> Overview([FromQuery] AnalyticsQuery query, CancellationToken ct) =>
        Ok(await analytics.GetOverviewAsync(query, ct));

    // Tra so dem su kien theo o va so do map.
    // GetHeatmapAsync nhận mã bản đồ, kích thước ô và loại sự kiện để trả số sự kiện mỗi ô cùng sơ đồ nếu có.
    [HttpGet("heatmap")]
    public async Task<ActionResult<HeatmapDto>> Heatmap([FromQuery] HeatmapQuery query, CancellationToken ct) =>
        Ok(await analytics.GetHeatmapAsync(query, ct));

    // Tra so phien theo tung moc nhiem vu.
    // GetFunnelAsync trả số phiên bắt đầu, đi qua từng mục tiêu và hoàn thành nhiệm vụ theo bộ lọc chung.
    [HttpGet("funnel")]
    public async Task<ActionResult<FunnelDto>> Funnel([FromQuery] AnalyticsQuery query, CancellationToken ct) =>
        Ok(await analytics.GetFunnelAsync(query, ct));

    // Tra thong ke su dung vu khi.
    // GetWeaponsAsync trả số phát bắn, số lượt hạ gục và tỷ lệ sử dụng mỗi vũ khí trong các phiên đã kết thúc.
    [HttpGet("weapons")]
    public async Task<ActionResult<WeaponUsageDto>> Weapons([FromQuery] AnalyticsQuery query, CancellationToken ct) =>
        Ok(await analytics.GetWeaponsAsync(query, ct));

    // Tra phan bo loi choi va luot bi phat hien.
    // GetPlaystyleAsync trả tỷ lệ hạ gục lén, phân bố theo khoảng và thống kê số lần bị phát hiện.
    [HttpGet("playstyle")]
    public async Task<ActionResult<PlaystyleDto>> Playstyle([FromQuery] AnalyticsQuery query, CancellationToken ct) =>
        Ok(await analytics.GetPlaystyleAsync(query, ct));

    // Tra chi so doi chieu giua hai ban noi dung.
    // Nhận hai ID phiên bản A và B từ query string. CompareVersionsAsync áp dụng cùng bộ lọc cho cả hai.
    [HttpGet("versions/compare")]
    public async Task<ActionResult<VersionComparisonDto>> CompareVersions([FromQuery] VersionCompareQuery query, CancellationToken ct) =>
        Ok(await analytics.CompareVersionsAsync(query, ct));

    // Tra chi so theo nhom solver.
    // Classical vs quantum-inspired; source is required
    // GetAiComparisonAsync yêu cầu nguồn human/replay và kiểu nhóm theo cấu hình hoặc họ solver.
    [HttpGet("ai/comparison")]
    public async Task<ActionResult<IReadOnlyList<AiComparisonRowDto>>> AiComparison([FromQuery] AiComparisonQuery query, CancellationToken ct) =>
        Ok(await analytics.GetAiComparisonAsync(query, ct));

    // Tra do tre solver theo kich thuoc bai toan.
    // Latency by number of agents and nodes; source is required
    // GetScalabilityAsync yêu cầu nguồn human/replay và trả số liệu theo cấu hình, số tác nhân và khoảng số nút.
    [HttpGet("ai/scalability")]
    public async Task<ActionResult<IReadOnlyList<ScalabilityRowDto>>> Scalability([FromQuery] AnalyticsQuery query, CancellationToken ct) =>
        Ok(await analytics.GetScalabilityAsync(query, ct));

    // Tao phan hoi tai xuong CSV telemetry.
    // dataset: sessions, events (needs from and to, at most 92 days apart), encounters or coordination-results
    // Nhận tên tập dữ liệu từ URL và bộ lọc từ query string. PrepareExportAsync kiểm tra đầu vào trước khi
    // thiết lập header tải tệp. Hàm ghi CSV sau đó đẩy từng dòng vào Response.Body.
    [HttpGet("export/{dataset}")]
    [Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Analyst}")]
    [Produces("text/csv")]
    public async Task Export(string dataset, [FromQuery] AnalyticsQuery query, CancellationToken ct)
    {
        var export = await analytics.PrepareExportAsync(dataset, query, ct);

        Response.ContentType = "text/csv; charset=utf-8";
        Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = export.FileName }.ToString();
        await export.WriteAsync(Response.Body, ct);
    }
}
