using Microsoft.AspNetCore.Identity;
using ShadowVale.BLL.DTOs.Auth;
using ShadowVale.BLL.DTOs.Users;
using ShadowVale.BLL.Exceptions;
using ShadowVale.BLL.Interfaces;
using ShadowVale.BLL.Mappings;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.BLL.Services;

// Triển khai IAuthService. IUserRepository đọc/ghi users, IRefreshTokenRepository quản lý bản ghi phiên trong refresh_tokens,
// và ITokenService tạo hoặc băm token trong bộ nhớ. Hai repository dùng chung DbContext trong phạm vi request.
public class AuthService(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    IPasswordHasher<User> passwordHasher,
    ITokenService tokenService,
    TimeProvider time) : IAuthService
{
    // Dùng chung thông báo cho refresh token không tìm thấy, đã bị thu hồi, hết hạn hoặc thuộc tài khoản bị vô hiệu hóa.
    private const string InvalidRefreshToken = "Invalid or expired refresh token.";

    // Middleware JWT truyền claim sid và sub. IRefreshTokenRepository xác minh phiên thuộc tài khoản đó, còn hạn và chưa bị thu hồi.
    public Task<bool> IsSessionActiveAsync(Guid sessionId, Guid userId, CancellationToken ct = default) =>
        refreshTokens.IsSessionActiveAsync(sessionId, userId, Now, ct);

    // Chuẩn hóa username/email rồi tìm User qua IUserRepository. Đối chiếu hash và kiểm tra IsActive.
    // Khi hợp lệ, cập nhật LastLoginAt, nâng cấp hash nếu cần và gọi IssueTokensAsync để lưu phiên.
    public async Task<LoginResult> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var user = await users.GetByUsernameOrEmailAsync(UserMappings.NormalizeIdentifier(request.UsernameOrEmail), ct);
        if (user is null) return new(null, LoginFailure.InvalidCredentials);

        var result = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (result == PasswordVerificationResult.Failed)
            return new(null, LoginFailure.InvalidCredentials);

        if (!user.IsActive)
            return new(null, LoginFailure.AccountDeactivated);

        // Hash was made with older hasher settings: upgrade it while we have the plain password
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        user.LastLoginAt = Now;
        return new(await IssueTokensAsync(user, ct));
    }

    // Băm token nhận từ client rồi tra refresh_tokens kèm User. Token hợp lệ được đánh dấu thu hồi trước khi tạo cặp mới.
    // Nếu token đã bị thu hồi được gửi lại, IRefreshTokenRepository thu hồi các phiên còn lại của tài khoản.
    public async Task<AuthResponse> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var stored = await refreshTokens.GetByHashWithUserAsync(tokenService.HashRefreshToken(refreshToken), ct)
            ?? throw new UnauthorizedException(InvalidRefreshToken);

        if (stored.RevokedAt is not null)
        {
            // A rotated-out token being replayed means it was stolen (or the client is buggy):
            // end every session of this user so the thief's copy dies too
            await refreshTokens.RevokeAllForUserAsync(stored.UserId, Now, ct);
            throw new UnauthorizedException(InvalidRefreshToken);
        }

        if (stored.ExpiresAt <= Now || !stored.User.IsActive)
            throw new UnauthorizedException(InvalidRefreshToken);

        // Rotation: each refresh token works exactly once
        stored.RevokedAt = Now;
        return await IssueTokensAsync(stored.User, ct);
    }

    // Tra phiên theo hash rồi đặt RevokedAt và lưu qua IRefreshTokenRepository nếu phiên tồn tại và chưa bị thu hồi.
    public async Task LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        var stored = await refreshTokens.GetByHashWithUserAsync(tokenService.HashRefreshToken(refreshToken), ct);

        // Idempotent: logging out with an unknown or already-revoked token is not an error
        if (stored is null || stored.RevokedAt is not null)
            return;

        stored.RevokedAt = Now;
        await refreshTokens.SaveChangesAsync(ct);
    }

    // Dùng IUserRepository lấy User theo ID từ JWT, trả UserDto hoặc báo không tìm thấy.
    public async Task<UserDto> GetCurrentUserAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct) ?? throw new NotFoundException(nameof(User), userId);
        return user.ToDto();
    }

    // Đọc User từ users, kiểm tra mật khẩu hiện tại rồi lưu hash mới bằng IUserRepository.
    // Sau khi lưu, IRefreshTokenRepository đánh dấu thu hồi toàn bộ phiên của tài khoản.
    public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct) ?? throw new NotFoundException(nameof(User), userId);

        if (passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed)
            throw new ValidationException(nameof(request.CurrentPassword), "Current password is incorrect.");

        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        await users.SaveChangesAsync(ct);

        await refreshTokens.RevokeAllForUserAsync(user.Id, Now, ct);
    }

    // Lấy giờ UTC từ TimeProvider dùng khi kiểm tra hạn và ghi thời điểm đăng nhập hoặc thu hồi.
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    // ITokenService tạo refresh token ngẫu nhiên và ký access JWT gắn với ID phiên mới.
    // Lưu bản băm, hạn dùng và UserId qua IRefreshTokenRepository, sau đó trả cặp token gốc cho client.
    private async Task<AuthResponse> IssueTokensAsync(User user, CancellationToken ct)
    {
        var (refreshToken, refreshHash, refreshExpiresAt) = tokenService.CreateRefreshToken();

        var session = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshHash,
            ExpiresAt = refreshExpiresAt
        };
        var (accessToken, accessExpiresAt) = tokenService.CreateAccessToken(user, session.Id);
        await refreshTokens.AddAsync(session, ct);

        // Repositories share the scoped DbContext, so this also saves pending User changes
        await refreshTokens.SaveChangesAsync(ct);

        return new AuthResponse(accessToken, accessExpiresAt, refreshToken, refreshExpiresAt, user.ToDto());
    }
}
