using ShadowVale.BLL.DTOs.Solvers;
using ShadowVale.BLL.Exceptions;
using ShadowVale.BLL.Interfaces;
using ShadowVale.BLL.Mappings;
using ShadowVale.BLL.Validators;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.BLL.Services;

// Triển khai ISolverConfigurationService và dùng ISolverConfigurationRepository để đọc/ghi solver_configurations.
// Repository đếm tham chiếu từ game_sessions và coordination_results để bảo vệ cấu hình đã dùng trong thử nghiệm.
public class SolverConfigurationService(ISolverConfigurationRepository configurations) : ISolverConfigurationService
{
    // Chuyển Family và Algorithm từ chuỗi thành enum, rồi truyền cả IsActive cho ISolverConfigurationRepository.SearchAsync.
    // Ánh xạ các cấu hình và số lượt tham chiếu thành danh sách SolverConfigurationDto.
    public async Task<IReadOnlyList<SolverConfigurationDto>> GetAllAsync(SolverConfigurationQuery query, CancellationToken ct = default)
    {
        var family = EnumParsing.ParseOptional<SolverFamily>(query.Family, nameof(query.Family));
        var algorithm = EnumParsing.ParseOptional<SolverAlgorithm>(query.Algorithm, nameof(query.Algorithm));

        var items = await configurations.SearchAsync(family, algorithm, query.IsActive, ct);
        return items.Select(u => u.ToDto()).ToList();
    }

    // Dùng FindUsageAsync đọc cấu hình và số phiên/kết quả theo ID, sau đó chuyển sang DTO.
    public async Task<SolverConfigurationDto> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        (await FindUsageAsync(id, ct)).ToDto();

    // Đọc thuật toán từ request, chuẩn hóa Params và QuboWeights qua SolverParamsValidator, kiểm tra Code chưa tồn tại.
    // Xác định Family theo thuật toán, rồi lưu cấu hình với IsActive = false qua ISolverConfigurationRepository.
    public async Task<SolverConfigurationDto> CreateAsync(CreateSolverConfigurationRequest request, CancellationToken ct = default)
    {
        var algorithm = EnumParsing.Parse<SolverAlgorithm>(request.Algorithm, nameof(request.Algorithm));
        var (parameters, weights) = SolverParamsValidator.Validate(algorithm, request.Params, request.QuboWeights);
        await EnsureCodeFreeAsync(request.Code, ct);

        // Created inactive: it joins the A/B test only when switched on (which checks fairness)
        var configuration = new SolverConfiguration
        {
            Code = request.Code,
            Name = request.Name.Trim(),
            Algorithm = algorithm,
            Family = algorithm.Family(),
            Library = request.Library?.Trim(),
            Params = parameters,
            QuboWeights = weights,
            TimeBudgetMs = request.TimeBudgetMs,
            IsActive = false
        };

        return await AddAsync(configuration, ct);
    }

    // Đọc cấu hình và số lượt sử dụng từ repository. Nếu đã có phiên hoặc kết quả tham chiếu, thao tác này chỉ cho đổi Name.
    // Với cấu hình đang bật, kiểm tra lại điều kiện so sánh A/B trước khi lưu.
    public async Task<SolverConfigurationDto> UpdateAsync(Guid id, UpdateSolverConfigurationRequest request, CancellationToken ct = default)
    {
        var usage = await FindUsageAsync(id, ct);
        var configuration = await FindAsync(id, ct);
        var (parameters, weights) = SolverParamsValidator.Validate(configuration.Algorithm, request.Params, request.QuboWeights);
        var library = request.Library?.Trim();

        var settingsChanged = configuration.Library != library
            || !SameJson(configuration.Params, parameters)
            || !SolverParamsValidator.SameWeights(configuration.QuboWeights, weights)
            || configuration.TimeBudgetMs != request.TimeBudgetMs;

        if (settingsChanged && usage.IsUsed)
            throw new ConflictException(
                $"Solver configuration '{configuration.Code}' already has recorded sessions or results, so only its name can change. " +
                "Clone it to try other settings.");

        configuration.Name = request.Name.Trim();
        configuration.Library = library;
        configuration.Params = parameters;
        configuration.QuboWeights = weights;
        configuration.TimeBudgetMs = request.TimeBudgetMs;

        if (configuration.IsActive)
            await EnsureFairAsync(configuration, ct);

        await DatabaseErrors.GuardAsync(() => configurations.SaveChangesAsync(ct));
        return (usage with { Configuration = configuration }).ToDto();
    }

    // Đọc cấu hình nguồn theo ID, sao chép các thông số và dùng Code/Name mới từ request. Bản sao được lưu ở trạng thái chưa kích hoạt.
    public async Task<SolverConfigurationDto> CloneAsync(Guid id, CloneSolverConfigurationRequest request, CancellationToken ct = default)
    {
        var source = await FindAsync(id, ct);
        await EnsureCodeFreeAsync(request.Code, ct);

        var clone = new SolverConfiguration
        {
            Code = request.Code,
            Name = request.Name.Trim(),
            Algorithm = source.Algorithm,
            Family = source.Family,
            Library = source.Library,
            Params = source.Params,
            QuboWeights = source.QuboWeights,
            TimeBudgetMs = source.TimeBudgetMs,
            IsActive = false
        };

        return await AddAsync(clone, ct);
    }

    // Đọc cấu hình theo ID. Khi chuyển sang bật, đối chiếu TimeBudgetMs và QuboWeights với các cấu hình đang bật khác.
    // Lưu trạng thái rồi đọc lại cấu hình kèm số phiên và kết quả tham chiếu để trả về.
    public async Task<SolverConfigurationDto> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
    {
        var configuration = await FindAsync(id, ct);

        if (isActive && !configuration.IsActive)
        {
            await EnsureFairAsync(configuration, ct);
            configuration.IsActive = true;
        }
        else if (!isActive)
        {
            configuration.IsActive = false;
        }

        await configurations.SaveChangesAsync(ct);
        return (await FindUsageAsync(id, ct)).ToDto();
    }

    // Tra số lượt tham chiếu trước khi xóa qua repository. Khóa ngoại trong PostgreSQL bảo vệ tham chiếu phát sinh sau bước kiểm tra.
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var usage = await FindUsageAsync(id, ct);
        if (usage.IsUsed)
            throw new ConflictException(
                $"Solver configuration '{usage.Configuration.Code}' has recorded sessions or results and cannot be deleted. Deactivate it instead.");

        configurations.Remove(await FindAsync(id, ct));
        // A session may have been assigned it in the meantime: the foreign key then refuses the delete (409)
        await DatabaseErrors.GuardAsync(() => configurations.SaveChangesAsync(ct));
    }

    // Đọc các cấu hình đang bật qua ISolverConfigurationRepository.GetActiveAsync và bỏ qua cấu hình đang xét.
    // Báo xung đột khi một cấu hình khác có TimeBudgetMs hoặc trọng số QUBO khác.
    private async Task EnsureFairAsync(SolverConfiguration configuration, CancellationToken ct)
    {
        var others = (await configurations.GetActiveAsync(ct)).Where(c => c.Id != configuration.Id).ToList();
        var mismatch = others.FirstOrDefault(c =>
            c.TimeBudgetMs != configuration.TimeBudgetMs || !SolverParamsValidator.SameWeights(c.QuboWeights, configuration.QuboWeights));

        if (mismatch is not null)
            throw new ConflictException(
                $"Active solver configurations must share the same timeBudgetMs and quboWeights for a fair comparison, " +
                $"but '{mismatch.Code}' uses {mismatch.TimeBudgetMs} ms and {mismatch.QuboWeights}. " +
                "Align the settings or deactivate the other configuration first.");
    }

    // Tra Code trong solver_configurations qua repository. Báo xung đột nếu mã đã được dùng.
    private async Task EnsureCodeFreeAsync(string code, CancellationToken ct)
    {
        if (await configurations.CodeExistsAsync(code, ct))
            throw new ConflictException($"Solver configuration code '{code}' is already taken.");
    }

    // Thêm entity qua repository, lưu thay đổi và trả DTO với số phiên và kết quả ban đầu bằng 0.
    private async Task<SolverConfigurationDto> AddAsync(SolverConfiguration configuration, CancellationToken ct)
    {
        await configurations.AddAsync(configuration, ct);
        // Two requests racing for the same code: the unique index turns the loser into a 409
        await DatabaseErrors.GuardAsync(() => configurations.SaveChangesAsync(ct));
        return new SolverConfigurationUsage(configuration, 0, 0).ToDto();
    }

    // Tra entity đang được EF theo dõi theo ID qua repository. Báo 404 nếu không có cấu hình tương ứng.
    private async Task<SolverConfiguration> FindAsync(Guid id, CancellationToken ct) =>
        await configurations.GetByIdAsync(id, ct) ?? throw new NotFoundException("Solver configuration", id);

    // Lấy SolverConfigurationUsage từ ISolverConfigurationRepository.GetUsageAsync, gồm entity và hai bộ đếm tham chiếu.
    private async Task<SolverConfigurationUsage> FindUsageAsync(Guid id, CancellationToken ct) =>
        await configurations.GetUsageAsync(id, ct) ?? throw new NotFoundException("Solver configuration", id);

    // Phân tích hai chuỗi Params rồi so sánh cây JSON để nhận diện thay đổi cấu hình theo giá trị.
    private static bool SameJson(string a, string b) =>
        System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(a), System.Text.Json.Nodes.JsonNode.Parse(b));
}
