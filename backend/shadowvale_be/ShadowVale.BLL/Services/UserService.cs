using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ShadowVale.BLL.DTOs.Common;
using ShadowVale.BLL.DTOs.Users;
using ShadowVale.BLL.Exceptions;
using ShadowVale.BLL.Interfaces;
using ShadowVale.BLL.Mappings;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.BLL.Services;

// Triển khai IUserService. Các thao tác quản lý tài khoản phục vụ API dành cho Admin, gồm cả việc cấp tài khoản Designer và Analyst.
// IUserRepository đọc/ghi users. IRefreshTokenRepository cập nhật refresh_tokens khi quyền hoặc mật khẩu thay đổi.
public class UserService(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    IPasswordHasher<User> passwordHasher,
    TimeProvider time) : IUserService
{
    // Middleware JWT đối chiếu ID và vai trò trong token với users qua IUserRepository.
    // Chỉ chấp nhận nếu tài khoản còn hoạt động và vai trò trong DB trùng với claim.
    public async Task<bool> IsAccessAllowedAsync(Guid userId, string role, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct);
        return user is { IsActive: true } && user.Role.ToString() == role;
    }

    // Kiểm tra Page từ 1 đến 1.000.000 và PageSize từ 1 đến 100, rồi chuyển bộ lọc vai trò sang UserRole.
    // IUserRepository.SearchAsync lọc và phân trang trong DB. Hàm ánh xạ các User thành UserDto và giữ tổng số bản ghi.
    public async Task<PagedResult<UserDto>> GetUsersAsync(UserQuery query, CancellationToken ct = default)
    {
        if (query.Page is < 1 or > 1000000 || query.PageSize is < 1 or > 100)
            throw new ValidationException("Page", "Page must be 1-1000000 and PageSize must be 1-100.");
        var role = string.IsNullOrWhiteSpace(query.Role) ? (UserRole?)null : UserMappings.ParseRole(query.Role);

        var (items, total) = await users.SearchAsync(query.Search, role, query.IsActive, query.Page, query.PageSize, ct);
        return new PagedResult<UserDto>(items.Select(u => u.ToDto()).ToList(), query.Page, query.PageSize, total);
    }

    // Đọc tài khoản bằng FindAsync, rồi ánh xạ sang UserDto chỉ gồm các trường dùng trong API.
    public async Task<UserDto> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        (await FindAsync(id, ct)).ToDto();

    // Chuẩn hóa username/email, kiểm tra vai trò và trùng định danh trong users.
    // Băm mật khẩu bằng IPasswordHasher<User>, thêm bản ghi qua IUserRepository, lưu và trả UserDto.
    public async Task<UserDto> CreateAsync(CreateUserRequest request, CancellationToken ct = default)
    {
        var role = UserMappings.ParseRole(request.Role);
        var username = UserMappings.NormalizeIdentifier(request.Username);
        var email = UserMappings.NormalizeIdentifier(request.Email);

        if (await users.UsernameExistsAsync(username, ct))
            throw new ConflictException($"Username '{username}' is already taken.");
        if (await users.EmailExistsAsync(email, ct: ct))
            throw new ConflictException($"Email '{email}' is already in use.");

        var user = new User
        {
            Username = username,
            Email = email,
            FullName = request.FullName?.Trim(),
            Role = role
        };
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        await users.AddAsync(user, ct);
        await SaveAsync(ct);
        return user.ToDto();
    }

    // Đọc tài khoản đích qua IUserRepository, yêu cầu IsActive và kiểm tra email chưa thuộc tài khoản khác.
    // Nếu đổi vai trò hoặc trạng thái, lưu User và đánh dấu thu hồi các refresh token trong cùng giao dịch.
    public async Task<UserDto> UpdateAsync(Guid id, UpdateUserRequest request, Guid currentUserId, CancellationToken ct = default)
    {
        if (request.IsActive is null)
            throw new ValidationException("IsActive", "IsActive is required.");
        var user = await FindAsync(id, ct);
        var role = UserMappings.ParseRole(request.Role);
        var email = UserMappings.NormalizeIdentifier(request.Email);

        // Bảo vệ tài khoản Admin đang thao tác khỏi việc tự hạ vai trò hoặc tự vô hiệu hóa.
        if (id == currentUserId && (role != UserRole.Admin || !request.IsActive.Value))
            throw new ConflictException("You cannot remove your own Admin role or deactivate your own account.");

        if (email != user.Email && await users.EmailExistsAsync(email, user.Id, ct))
            throw new ConflictException($"Email '{email}' is already in use.");

        var accessChanged = user.Role != role || user.IsActive != request.IsActive;

        user.Email = email;
        user.FullName = request.FullName?.Trim();
        user.Role = role;
        user.IsActive = request.IsActive.Value;
        if (accessChanged)
            await users.ExecuteInTransactionAsync(async () =>
            {
                await SaveAsync(ct);
                await refreshTokens.RevokeAllForUserAsync(user.Id, time.GetUtcNow().UtcDateTime, ct);
            }, ct);
        else
            await SaveAsync(ct);

        return user.ToDto();
    }

    // Đọc tài khoản đích từ users, băm mật khẩu mới rồi lưu hash và thu hồi mọi phiên của tài khoản trong cùng giao dịch.
    public async Task ResetPasswordAsync(Guid id, ResetPasswordRequest request, CancellationToken ct = default)
    {
        var user = await FindAsync(id, ct);

        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        await users.ExecuteInTransactionAsync(async () =>
        {
            await SaveAsync(ct);
            await refreshTokens.RevokeAllForUserAsync(user.Id, time.GetUtcNow().UtcDateTime, ct);
        }, ct);
    }

    // Ghi các thay đổi qua IUserRepository.SaveChangesAsync. Chuyển lỗi chỉ mục duy nhất của username/email từ PostgreSQL thành lỗi xung đột.
    private async Task SaveAsync(CancellationToken ct)
    {
        try { await users.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_users_username" or "ix_users_email" })
        {
            throw new ConflictException("Username or email is already in use.");
        }
    }

    // Tra hàng User theo ID qua IUserRepository.GetByIdAsync. Báo NotFoundException nếu bảng users không có tài khoản tương ứng.
    private async Task<User> FindAsync(Guid id, CancellationToken ct) =>
        await users.GetByIdAsync(id, ct) ?? throw new NotFoundException(nameof(User), id);
}
