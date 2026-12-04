using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ShadowVale.API.Extensions;
using ShadowVale.BLL.DTOs.Auth;
using ShadowVale.BLL.DTOs.Users;
using ShadowVale.BLL.Interfaces;

namespace ShadowVale.API.Controllers;

// Xác thực dùng chung cho các tài khoản nội bộ, gồm cả Admin. IAuthService điều phối dữ liệu users và refresh_tokens.
[ApiController]
[Route("api/auth")]
public class AuthController(IAuthService authService) : ControllerBase
{
    // Rate-limit policy for the anonymous endpoints that accept secrets (see Program.cs)
    public const string RateLimitPolicy = "auth";

    // Nhận username/email và mật khẩu từ body, rồi gọi IAuthService để đối chiếu tài khoản và tạo phiên.
    // Trả 200 kèm token nếu thành công, 401 nếu sai thông tin hoặc 403 nếu tài khoản đã bị vô hiệu hóa.
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicy)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        var result = await authService.LoginAsync(request, ct);
        if (result.Failure is null) return Ok(result.Data);
        var disabled = result.Failure == LoginFailure.AccountDeactivated;
        var message = disabled ? "This account has been deactivated." : "Invalid username or password.";
        var problem = new ProblemDetails
        {
            Status = disabled ? StatusCodes.Status403Forbidden : StatusCodes.Status401Unauthorized,
            Title = disabled ? "Forbidden" : "Unauthorized",
            Detail = message, Instance = Request.Path
        };
        problem.Extensions["code"] = disabled ? "ACCOUNT_DEACTIVATED" : "INVALID_CREDENTIALS";
        problem.Extensions["message"] = message;
        problem.Extensions["traceId"] = HttpContext.TraceIdentifier;
        var response = new ObjectResult(problem) { StatusCode = problem.Status };
        response.ContentTypes.Add("application/problem+json");
        return response;
    }

    // Nhận refresh token từ body. IAuthService kiểm tra phiên đã lưu rồi xoay refresh token và trả cặp token mới.
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicy)]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshTokenRequest request, CancellationToken ct) =>
        Ok(await authService.RefreshAsync(request.RefreshToken, ct));

    // Nhận refresh token từ body để thu hồi phiên và trả 204. Endpoint cho phép đăng xuất khi access token đã hết hạn.
    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(RefreshTokenRequest request, CancellationToken ct)
    {
        await authService.LogoutAsync(request.RefreshToken, ct);
        return NoContent();
    }

    // Đọc ID từ claim sub của JWT. IAuthService lấy tài khoản hiện tại từ users và trả UserDto.
    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserDto>> Me(CancellationToken ct) =>
        Ok(await authService.GetCurrentUserAsync(User.GetUserId(), ct));

    // Lấy ID từ JWT và hai mật khẩu từ body. Trả 204 sau khi IAuthService xác minh mật khẩu cũ, lưu hash mới và thu hồi các phiên.
    [HttpPut("me/password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        await authService.ChangePasswordAsync(User.GetUserId(), request, ct);
        return NoContent();
    }
}
