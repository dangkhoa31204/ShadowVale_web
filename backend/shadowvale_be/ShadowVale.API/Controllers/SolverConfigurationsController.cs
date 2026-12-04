using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShadowVale.BLL.Constants;
using ShadowVale.BLL.DTOs.Solvers;
using ShadowVale.BLL.Interfaces;

namespace ShadowVale.API.Controllers;

// Admin, Analyst và Designer được đọc cấu hình solver. Các endpoint ghi yêu cầu Designer.
// Controller chuyển yêu cầu qua ISolverConfigurationService, lớp service dùng ISolverConfigurationRepository để đọc/ghi dữ liệu.
[ApiController]
[Route("api/solver-configurations")]
[Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Analyst},{AppRoles.Designer}")]
public class SolverConfigurationsController(ISolverConfigurationService solverConfigurations) : ControllerBase
{
    private const string Editors = AppRoles.Designer;

    // Nhận Family, Algorithm và IsActive từ query string. Trả danh sách cấu hình kèm số phiên và kết quả tham chiếu từng cấu hình.
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<SolverConfigurationDto>>> GetAll([FromQuery] SolverConfigurationQuery query, CancellationToken ct) =>
        Ok(await solverConfigurations.GetAllAsync(query, ct));

    // Lấy ID từ đường dẫn và trả cấu hình đã lưu kèm thống kê sử dụng, hoặc 404 nếu không tìm thấy.
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SolverConfigurationDto>> GetById(Guid id, CancellationToken ct) =>
        Ok(await solverConfigurations.GetByIdAsync(id, ct));

    // Designer gửi thông số từ body để tạo một cấu hình chưa kích hoạt. Trả 201 kèm dữ liệu và đường dẫn đến GetById.
    [HttpPost]
    [Authorize(Roles = Editors)]
    public async Task<ActionResult<SolverConfigurationDto>> Create(CreateSolverConfigurationRequest request, CancellationToken ct)
    {
        var configuration = await solverConfigurations.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = configuration.Id }, configuration);
    }

    // Designer truyền ID từ route và thông số mới từ body. Service giới hạn chỉnh sửa dựa trên lịch sử sử dụng cấu hình.
    [HttpPut("{id:guid}")]
    [Authorize(Roles = Editors)]
    public async Task<ActionResult<SolverConfigurationDto>> Update(Guid id, UpdateSolverConfigurationRequest request, CancellationToken ct) =>
        Ok(await solverConfigurations.UpdateAsync(id, request, ct));

    // Designer truyền ID cấu hình nguồn cùng mã và tên mới. Service sao chép cấu hình đã lưu và controller trả 201.
    [HttpPost("{id:guid}/clone")]
    [Authorize(Roles = Editors)]
    public async Task<ActionResult<SolverConfigurationDto>> Clone(Guid id, CloneSolverConfigurationRequest request, CancellationToken ct)
    {
        var configuration = await solverConfigurations.CloneAsync(id, request, ct);
        return CreatedAtAction(nameof(GetById), new { id = configuration.Id }, configuration);
    }

    // Designer truyền IsActive từ body. Service kiểm tra ngân sách thời gian và trọng số QUBO giữa các cấu hình khi bật.
    [HttpPatch("{id:guid}/active")]
    [Authorize(Roles = Editors)]
    public async Task<ActionResult<SolverConfigurationDto>> SetActive(Guid id, SetSolverConfigurationActiveRequest request, CancellationToken ct) =>
        Ok(await solverConfigurations.SetActiveAsync(id, request.IsActive, ct));

    // Designer truyền ID cần xóa. Trả 204 khi xóa thành công, hoặc 409 nếu cấu hình đã được phiên chơi hay kết quả tham chiếu.
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = Editors)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await solverConfigurations.DeleteAsync(id, ct);
        return NoContent();
    }
}
