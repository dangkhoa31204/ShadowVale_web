using System.Text.Json;
using ShadowVale.BLL.DTOs.Analytics;
using ShadowVale.BLL.Exceptions;
using ShadowVale.BLL.Interfaces;
using ShadowVale.BLL.Mappings;
using ShadowVale.Contracts.Telemetry;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Queries;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.BLL.Services;

// Tong hop telemetry va xuat CSV theo tung nguon.
// Triển khai IAnalyticsService. IAnalyticsRepository (AnalyticsRepository) tổng hợp telemetry trong PostgreSQL.
// IGameContentRepository (GameContentRepository) kiểm tra phiên bản và đọc sơ đồ bản đồ từ gói nội dung đã phát hành.
public class AnalyticsService(IAnalyticsRepository analytics, IGameContentRepository content) : IAnalyticsService
{
    private static readonly TimeSpan MaxRange = TimeSpan.FromDays(366);
    private static readonly TimeSpan MaxEventExportRange = TimeSpan.FromDays(92);
    private static readonly string[] DefaultHeatmapEvents = [TelemetryEventTypes.PlayerDeath, TelemetryEventTypes.PlayerSpotted];

    // Lay cac version tung phat hanh cho bo loc.
    // Gọi IGameContentRepository.GetEverPublishedVersionsAsync để đọc ContentVersions có PublishedAt và Bundle.
    // Chuyển các cột metadata thành DTO cho bộ lọc, với IsLive chỉ đúng ở trạng thái Published.
    public async Task<IReadOnlyList<AnalyticsContentVersionDto>> GetContentVersionsAsync(CancellationToken ct = default) =>
        (await content.GetEverPublishedVersionsAsync(ct))
            .Select(v => new AnalyticsContentVersionDto(v.Id, v.VersionNo, v.Label, v.PublishedAt, v.IsLive))
            .ToList();

    // Lay tong quan telemetry theo bo loc.
    // Chuẩn hóa AnalyticsQuery bằng ToFilter rồi chuyển cho OverviewAsync để gom ba truy vấn tổng quan.
    public async Task<OverviewDto> GetOverviewAsync(AnalyticsQuery query, CancellationToken ct = default) =>
        await OverviewAsync(ToFilter(query), ct);

    // Gom su kien theo o va lay so do map.
    // Yêu cầu mã bản đồ và ô rộng 1–50 mét. Loại sự kiện phải thuộc TelemetryEventTypes.All, mặc định là chết và bị phát hiện.
    // IAnalyticsRepository đếm từ telemetry_events theo bản đồ của sự kiện. IGameContentRepository.GetMapNavGraphAsync
    // đọc sơ đồ từ Bundle của bản đã chọn hoặc bản đang phát hành để vẽ nền cho heatmap.
    public async Task<HeatmapDto> GetHeatmapAsync(HeatmapQuery query, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(query.MapCode))
            errors[nameof(query.MapCode)] = ["MapCode is required for a heat map."];
        if (query.CellSize is < 1 or > 50)
            errors[nameof(query.CellSize)] = ["CellSize must be between 1 and 50 metres."];
        var eventTypes = query.EventTypes is { Length: > 0 } ? query.EventTypes.Distinct().ToArray() : DefaultHeatmapEvents;
        if (eventTypes.Any(t => !TelemetryEventTypes.All.Contains(t)))
            errors[nameof(query.EventTypes)] = [$"Unknown event type. Allowed: {string.Join(", ", TelemetryEventTypes.All)}."];
        if (errors.Count > 0)
            throw new ValidationException(errors);

        // Loc map theo su kien vi mot phien co the qua nhieu map.
        var mapCode = query.MapCode!.Trim();
        var filter = ToFilter(query) with { MapCode = null };
        var cells = await analytics.GetHeatmapAsync(filter, mapCode, eventTypes, query.CellSize, ct);
        var map = ToMapOutline(await content.GetMapNavGraphAsync(query.ContentVersionId, mapCode, ct));
        return new HeatmapDto(mapCode, query.CellSize, eventTypes, cells.Select(c => new HeatCellDto(c.X, c.Y, c.Count)).ToList(), map);
    }

    // Doc nav_graph va bo qua neu thieu hoac sai cu phap.
    // Chuyển JSON nav_graph thành các nút X/Z cùng cờ chỗ nấp và đường thoát, rồi nối các cạnh theo chỉ số nút.
    // Bỏ nút thiếu trường, trùng ID và cạnh tự nối. Trả null khi không có nút hợp lệ hoặc JSON sai cú pháp.
    private static HeatmapMapDto? ToMapOutline(string? navGraph)
    {
        if (string.IsNullOrWhiteSpace(navGraph)) return null;
        try
        {
            using var doc = JsonDocument.Parse(navGraph);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("nodes", out var nodes) || nodes.ValueKind != JsonValueKind.Array)
                return null;
            var escapes = new HashSet<long>();
            if (doc.RootElement.TryGetProperty("escape_routes", out var routes) && routes.ValueKind == JsonValueKind.Array)
                foreach (var r in routes.EnumerateArray())
                    if (r.TryGetInt64(out var id)) escapes.Add(id);

            // Doi ID nut Unity thanh vi tri nut trong mang.
            var nodeIndexById = new Dictionary<long, int>();
            var list = new List<MapNodeDto>();
            var raw = new List<(long Id, JsonElement Node)>();
            foreach (var n in nodes.EnumerateArray())
            {
                if (n.ValueKind != JsonValueKind.Object || !Number(n, "id", out var idValue) || !Number(n, "x", out var x) || !Number(n, "z", out var z))
                    continue;
                var id = (long)idValue;
                if (!nodeIndexById.TryAdd(id, list.Count)) continue;
                list.Add(new MapNodeDto(x, z, n.TryGetProperty("is_cover", out var c) && c.ValueKind == JsonValueKind.True, escapes.Contains(id)));
                raw.Add((id, n));
            }
            if (list.Count == 0) return null;

            var edges = new HashSet<(int, int)>();
            foreach (var (id, n) in raw)
            {
                if (!n.TryGetProperty("neighbors", out var neighbors) || neighbors.ValueKind != JsonValueKind.Array) continue;
                foreach (var nb in neighbors.EnumerateArray())
                    if (nb.TryGetInt64(out var other) && nodeIndexById.TryGetValue(other, out var j) && j != nodeIndexById[id])
                        edges.Add((Math.Min(nodeIndexById[id], j), Math.Max(nodeIndexById[id], j)));
            }
            return new HeatmapMapDto(list, edges.OrderBy(e => e).Select(e => new[] { e.Item1, e.Item2 }).ToList());
        }
        catch (JsonException) { return null; }

        // Doc mot truong so trong JSON.
        // Chỉ chấp nhận thuộc tính JSON kiểu Number chuyển được sang double. Trả false khi trường thiếu hoặc sai kiểu.
        static bool Number(JsonElement e, string name, out double value)
        {
            value = 0;
            return e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetDouble(out value);
        }
    }

    // Lay tien do nhiem vu theo bo loc.
    // Chuẩn hóa AnalyticsQuery rồi gọi FunnelAsync để ghép số phiên từ game_sessions với các mốc từ telemetry_events.
    public async Task<FunnelDto> GetFunnelAsync(AnalyticsQuery query, CancellationToken ct = default) =>
        await FunnelAsync(ToFilter(query), ct);

    // Lay thong ke vu khi theo bo loc.
    // Chuẩn hóa bộ lọc rồi gọi WeaponsAsync để phân tích các bộ đếm trong trường stats của phiên đã kết thúc.
    public async Task<WeaponUsageDto> GetWeaponsAsync(AnalyticsQuery query, CancellationToken ct = default) =>
        await WeaponsAsync(ToFilter(query), ct);

    // Tinh phan bo loi choi va luot bi phat hien.
    // Lấy tổng hợp và histogram từ IAnalyticsRepository. Kho dữ liệu tính tỷ lệ hạ gục lén theo từng phiên kết thúc.
    // Service điền đủ 10 khoảng từ 0 đến 1 và đặt số đếm bằng 0 cho các khoảng trống.
    public async Task<PlaystyleDto> GetPlaystyleAsync(AnalyticsQuery query, CancellationToken ct = default)
    {
        var filter = ToFilter(query);
        var summary = await analytics.GetPlaystyleAsync(filter, ct);
        var buckets = (await analytics.GetStealthHistogramAsync(filter, ct)).ToDictionary(b => b.Bucket, b => b.Count);

        var histogram = Enumerable.Range(0, 10)
            .Select(i => new HistogramBucketDto(i / 10.0, (i + 1) / 10.0, buckets.GetValueOrDefault(i)))
            .ToList();
        return new PlaystyleDto(summary.Sessions, summary.SessionsWithoutKills, summary.AvgStealthRatio, summary.MedianStealthRatio,
            summary.AvgTimesDetected, summary.MedianTimesDetected, histogram);
    }

    // So sanh telemetry cua hai version.
    // Yêu cầu hai GUID khác rỗng và dùng IGameContentRepository.VersionExistsAsync để kiểm tra chúng trong ContentVersions.
    // Tạo hai báo cáo bằng SnapshotAsync với cùng bộ lọc, thay riêng ContentVersionId cho A và B.
    public async Task<VersionComparisonDto> CompareVersionsAsync(VersionCompareQuery query, CancellationToken ct = default)
    {
        if (query.A == Guid.Empty || query.B == Guid.Empty)
            throw new ValidationException("A", "Both content versions (a and b) are required.");
        foreach (var id in new[] { query.A, query.B })
        {
            if (!await content.VersionExistsAsync(id, ct))
                throw new NotFoundException("Content version", id);
        }

        var filter = ToFilter(query);
        return new VersionComparisonDto(
            await SnapshotAsync(filter with { ContentVersionId = query.A }, ct),
            await SnapshotAsync(filter with { ContentVersionId = query.B }, ct));
    }

    // So sanh chi so cua cac nhom solver.
    // Yêu cầu chọn human hoặc replay. IAnalyticsRepository đọc lượt chạm trán từ stats và lần lập kế hoạch lại từ
    // coordination_results, rồi service ghép các chỉ số theo ID phiên bản và nhóm solver được gán cho phiên.
    public async Task<IReadOnlyList<AiComparisonRowDto>> GetAiComparisonAsync(AiComparisonQuery query, CancellationToken ct = default)
    {
        var filter = ToFilter(query, sourceRequired: true);
        var groupBy = EnumParsing.Parse<AnalyticsGroupBy>(query.GroupBy, nameof(query.GroupBy));

        var encounters = await analytics.GetEncounterMetricsAsync(filter, groupBy, ct);
        var replans = await analytics.GetReplanMetricsAsync(filter, groupBy, ct);

        // Gop theo version va nhom, giu ca nhom chi co mot loai chi so.
        var rows = new Dictionary<(Guid? ContentVersionId, string SolverGroup), AiComparisonRowDto>();
        foreach (var e in encounters)
        {
            rows[(e.ContentVersionId, e.GroupKey)] = new AiComparisonRowDto(
                e.ContentVersionId, e.ContentVersionLabel, e.GroupKey, e.GroupLabel, e.Family,
                e.Sessions, e.Encounters, e.Captures, e.Escapes, Ratio(e.Captures, e.Encounters),
                e.AvgEscapeSeconds, e.MedianEscapeSeconds,
                Replans: 0, AvgCoordinationScore: null, LatencyP50Ms: null, LatencyP95Ms: null,
                LatencyP99Ms: null, WithinBudgetRate: null, FallbackRate: null);
        }
        foreach (var r in replans)
        {
            var key = (r.ContentVersionId, r.GroupKey);
            var row = rows.GetValueOrDefault(key) ?? new AiComparisonRowDto(
                r.ContentVersionId, r.ContentVersionLabel, r.GroupKey, r.GroupLabel, r.Family,
                Sessions: 0, Encounters: 0, Captures: 0, Escapes: 0, CaptureRate: null,
                AvgEscapeSeconds: null, MedianEscapeSeconds: null, Replans: 0, AvgCoordinationScore: null,
                LatencyP50Ms: null, LatencyP95Ms: null, LatencyP99Ms: null, WithinBudgetRate: null, FallbackRate: null);
            rows[key] = row with
            {
                Replans = r.Replans,
                AvgCoordinationScore = r.AvgCoordinationScore,
                LatencyP50Ms = r.LatencyP50,
                LatencyP95Ms = r.LatencyP95,
                LatencyP99Ms = r.LatencyP99,
                WithinBudgetRate = r.WithinBudgetRate,
                FallbackRate = r.FallbackRate
            };
        }

        return rows.Values.OrderBy(r => r.ContentVersionLabel).ThenBy(r => r.GroupLabel, StringComparer.Ordinal).ToList();
    }

    // Lay do tre solver theo kich thuoc bai toan.
    // Yêu cầu chọn human hoặc replay. IAnalyticsRepository tổng hợp coordination_results theo cấu hình thực sự chạy,
    // số tác nhân và nhóm 20 nút. Service lấy cận dưới từ SQL và cộng 19 để tạo cận trên cho DTO.
    public async Task<IReadOnlyList<ScalabilityRowDto>> GetScalabilityAsync(AnalyticsQuery query, CancellationToken ct = default)
    {
        var rows = await analytics.GetScalabilityAsync(ToFilter(query, sourceRequired: true), ct);
        return rows.Select(r => new ScalabilityRowDto(r.ConfigurationId, r.Code, r.Family, r.NumAgents, r.NodesFrom, r.NodesFrom + 19,
            r.Replans, r.LatencyP50, r.LatencyP95, r.AvgObjective, r.WithinBudgetRate)).ToList();
    }

    // Chon tap du lieu va chuan bi file CSV.
    // Kiểm tra bộ lọc, tạo tên tệp có nguồn dữ liệu và giờ UTC, rồi chọn cột CSV cùng hàm đọc của IAnalyticsRepository.
    // Hàm trả CsvExport chứa thao tác ghi. Dữ liệu chỉ được đọc khi controller gọi WriteAsync. Tên tập lạ trả lỗi 404.
    public Task<CsvExport> PrepareExportAsync(string dataset, AnalyticsQuery query, CancellationToken ct = default)
    {
        var filter = ToFilter(query);
        var stamp = $"{filter.Source.ToString().ToLowerInvariant()}-{DateTime.UtcNow:yyyyMMdd-HHmmss}";

        CsvExport export = dataset switch
        {
            "sessions" => new($"sessions-{stamp}.csv",
                (stream, token) => CsvWriter.WriteAsync(stream, CsvColumns.Sessions, analytics.ExportSessionsAsync(filter, token), token)),
            "events" => EventsExport(query, filter, stamp),
            "encounters" => new($"encounters-{stamp}.csv",
                (stream, token) => CsvWriter.WriteAsync(stream, CsvColumns.Encounters, analytics.ExportEncountersAsync(filter, token), token)),
            "coordination-results" => new($"coordination-results-{stamp}.csv",
                (stream, token) => CsvWriter.WriteAsync(stream, CsvColumns.Results, analytics.ExportResultsAsync(filter, token), token)),
            _ => throw new NotFoundException($"Unknown export '{dataset}'. Use sessions, events, encounters or coordination-results.")
        };
        return Task.FromResult(export);
    }

    // Xuat su kien voi khoang ngay toi da 92 ngay.
    // Bắt buộc cả From và To cho cửa sổ thời gian bắt đầu phiên. Nếu hợp lệ, hàm ghi đưa các dòng từ
    // IAnalyticsRepository.ExportEventsAsync vào CsvWriter theo bộ cột CsvColumns.Events.
    private CsvExport EventsExport(AnalyticsQuery query, AnalyticsFilter filter, string stamp)
    {
        if (query.From is null || query.To is null || query.To - query.From > MaxEventExportRange)
            throw new ValidationException("From", $"Exporting events needs From and To at most {MaxEventExportRange.Days} days apart.");
        return new CsvExport($"events-{stamp}.csv",
            (stream, token) => CsvWriter.WriteAsync(stream, CsvColumns.Events, analytics.ExportEventsAsync(filter, token), token));
    }

    // Gom chi so cho mot version.
    // Dùng bộ lọc đã gắn ID phiên bản để trả DTO chứa tổng quan, tiến độ nhiệm vụ và thống kê vũ khí của phiên bản đó.
    private async Task<VersionSnapshotDto> SnapshotAsync(AnalyticsFilter filter, CancellationToken ct) =>
        new(filter.ContentVersionId!.Value, await OverviewAsync(filter, ct), await FunnelAsync(filter, ct), await WeaponsAsync(filter, ct));

    // Tong hop phien, ket qua va so luong theo ngay.
    // Gọi ba truy vấn của IAnalyticsRepository trên game_sessions để lấy tổng hợp, nhóm kết quả và nhóm ngày UTC.
    // Tỷ trọng mỗi kết quả bằng số phiên có kết quả đó chia tổng số phiên.
    private async Task<OverviewDto> OverviewAsync(AnalyticsFilter filter, CancellationToken ct)
    {
        var summary = await analytics.GetOverviewAsync(filter, ct);
        var outcomes = await analytics.GetOutcomeCountsAsync(filter, ct);
        var perDay = await analytics.GetSessionsPerDayAsync(filter, ct);

        return new OverviewDto(summary.Sessions, summary.Players, summary.Unfinished, summary.AvgDurationSeconds, summary.MedianDurationSeconds,
            outcomes.Select(o => new OutcomeShareDto(o.Key, o.Count, Ratio(o.Count, summary.Sessions) ?? 0)).ToList(),
            perDay.Select(d => new DailyCountDto(d.Day, d.Count)).ToList());
    }

    // Dem phien bat dau, qua muc tieu va hoan thanh.
    // IAnalyticsRepository đếm phiên khởi tạo từ game_sessions và phiên riêng biệt tại mỗi mục tiêu hoặc mốc
    // hoàn thành từ telemetry_events. Service dùng số phiên khởi tạo làm mẫu số của các tỷ lệ.
    private async Task<FunnelDto> FunnelAsync(AnalyticsFilter filter, CancellationToken ct)
    {
        var started = await analytics.CountSessionsAsync(filter, finishedOnly: false, ct);
        var steps = await analytics.GetObjectiveStepsAsync(filter, ct);
        var completed = await analytics.CountMissionsCompletedAsync(filter, ct);

        return new FunnelDto(started,
            steps.Select(s => new FunnelStepDto(s.Step, s.Sessions, Ratio(s.Sessions, started), s.MapCode, s.ObjectiveCode)).ToList(),
            completed, Ratio(completed, started));
    }

    // Tinh muc su dung vu khi tren phien da ket thuc.
    // IAnalyticsRepository lấy số phiên đã kết thúc và thống kê shotsByWeapon, killsByWeapon từ game_sessions.stats.
    // Mỗi DTO chứa tỷ lệ hạ gục trên phát bắn và tỷ lệ phiên có bắn vũ khí trên tổng phiên đã kết thúc.
    private async Task<WeaponUsageDto> WeaponsAsync(AnalyticsFilter filter, CancellationToken ct)
    {
        var finished = await analytics.CountSessionsAsync(filter, finishedOnly: true, ct);
        var weapons = await analytics.GetWeaponsAsync(filter, ct);

        return new WeaponUsageDto(finished, weapons.Select(w => new WeaponDto(
            w.Weapon, w.Shots, w.Kills, Ratio(w.Kills, w.Shots), w.SessionsUsed, Ratio(w.SessionsUsed, finished))).ToList());
    }

    // Tinh ty le khi mau so khac 0.
    // Trả null khi mẫu số bằng 0 để DTO có thể biểu diễn trường hợp chưa đủ dữ liệu tính tỷ lệ.
    private static double? Ratio(long part, long whole) => whole == 0 ? null : (double)part / whole;

    // Kiem tra va chuan hoa bo loc telemetry.
    // Chuyển query HTTP thành bộ lọc DAL. Source mặc định là human và phải truyền rõ khi xem báo cáo solver.
    // Kiểm tra tên enum, thứ tự From/To và giới hạn 366 ngày khi có cả hai mốc. Chuẩn giờ UTC và cắt khoảng trắng mã bản đồ.
    private static AnalyticsFilter ToFilter(AnalyticsQuery query, bool sourceRequired = false)
    {
        var errors = new Dictionary<string, string[]>();

        var source = SessionSource.Human;
        if (string.IsNullOrWhiteSpace(query.Source))
        {
            if (sourceRequired)
                errors[nameof(query.Source)] = ["Choose 'human' or 'replay': solver comparisons never mix the two."];
        }
        else if (!EnumParsing.TryParse(query.Source, out source))
        {
            errors[nameof(query.Source)] = ["Source must be 'human' or 'replay'."];
        }

        SolverFamily? family = null;
        if (!string.IsNullOrWhiteSpace(query.Family))
        {
            if (EnumParsing.TryParse<SolverFamily>(query.Family, out var parsed))
                family = parsed;
            else
                errors[nameof(query.Family)] = [$"Family must be one of: {string.Join(", ", Enum.GetNames<SolverFamily>())}."];
        }

        if (query.From is { } from && query.To is { } to)
        {
            if (from > to)
                errors[nameof(query.From)] = ["From must not be after To."];
            else if (to - from > MaxRange)
                errors[nameof(query.To)] = [$"The time window can be at most {MaxRange.Days} days."];
        }

        if (errors.Count > 0)
            throw new ValidationException(errors);

        return new AnalyticsFilter(
            source,
            query.ContentVersionId,
            string.IsNullOrWhiteSpace(query.MapCode) ? null : query.MapCode.Trim(),
            query.From?.UtcDateTime,
            query.To?.UtcDateTime,
            query.SolverConfigurationId,
            family);
    }
}
