using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShadowVale.API.Extensions;
using ShadowVale.BLL.Constants;
using ShadowVale.BLL.DTOs.Common;
using ShadowVale.BLL.DTOs.Users;
using ShadowVale.BLL.Interfaces;

namespace ShadowVale.API.Controllers;

// Các endpoint quản lý tài khoản chỉ cho vai trò Admin. Controller chuyển yêu cầu qua IUserService;
// UserService dùng IUserRepository để đọc/ghi tài khoản và IRefreshTokenRepository để thu hồi phiên.
[ApiController]
[Route("api/users")]
[Authorize(Roles = AppRoles.Admin)]
public class UsersController(IUserService userService) : ControllerBase
{
    // Nhận từ khóa, vai trò, trạng thái và phân trang từ query string. Trả 200 với danh sách và tổng số tài khoản khớp bộ lọc.
    [HttpGet]
    public async Task<ActionResult<PagedResult<UserDto>>> GetUsers([FromQuery] UserQuery query, CancellationToken ct) =>
        Ok(await userService.GetUsersAsync(query, ct));

    // Lấy ID tài khoản từ đường dẫn. Trả 200 với UserDto, hoặc 404 nếu service không tìm thấy.
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<UserDto>> GetById(Guid id, CancellationToken ct) =>
        Ok(await userService.GetByIdAsync(id, ct));

    // Nhận thông tin tài khoản từ body. Trả 201 kèm UserDto và đường dẫn đến GetById sau khi lưu thành công.
    [HttpPost]
    public async Task<ActionResult<UserDto>> Create(CreateUserRequest request, CancellationToken ct)
    {
        var user = await userService.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = user.Id }, user);
    }

    // Nhận ID tài khoản đích từ route, dữ liệu cập nhật từ body và ID Admin thực hiện từ claim sub.
    // Đặt IsActive = false để khóa tài khoản và giữ tham chiếu trong các phiên bản nội dung, lịch sử duyệt.
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<UserDto>> Update(Guid id, UpdateUserRequest request, CancellationToken ct) =>
        Ok(await userService.UpdateAsync(id, request, User.GetUserId(), ct));

    // Nhận ID tài khoản từ route và mật khẩu mới từ body. Trả 204 sau khi service lưu hash và thu hồi toàn bộ phiên của tài khoản.
    [HttpPut("{id:guid}/password")]
    public async Task<IActionResult> ResetPassword(Guid id, ResetPasswordRequest request, CancellationToken ct)
    {
        await userService.ResetPasswordAsync(id, request, ct);
        return NoContent();
    }
}
