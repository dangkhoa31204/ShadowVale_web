using Microsoft.EntityFrameworkCore;
using ShadowVale.DAL.Data;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.DAL.Repositories;

// Triển khai IRefreshTokenRepository và kế thừa GenericRepository<RefreshToken> cho bảng shadowvale.refresh_tokens.
public class RefreshTokenRepository(ShadowValeDbContext context)
    : GenericRepository<RefreshToken>(context), IRefreshTokenRepository
{
    // Dùng truy vấn chỉ đọc để kiểm tra ID phiên, chủ sở hữu, RevokedAt và hạn dùng tại thời điểm UTC do service truyền vào.
    public Task<bool> IsSessionActiveAsync(Guid sessionId, Guid userId, DateTime now, CancellationToken ct = default) =>
        DbSet.AsNoTracking().AnyAsync(t => t.Id == sessionId && t.UserId == userId &&
            t.RevokedAt == null && t.ExpiresAt > now, ct);
    // Tìm refresh token theo TokenHash và nạp User qua khóa ngoại UserId để service kiểm tra trạng thái tài khoản và xoay phiên.
    public Task<RefreshToken?> GetByHashWithUserAsync(string tokenHash, CancellationToken ct = default) =>
        DbSet.Include(t => t.User).FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    // Cập nhật trực tiếp RevokedAt và UpdatedAt của các phiên chưa thu hồi theo UserId bằng ExecuteUpdateAsync.
    public Task RevokeAllForUserAsync(Guid userId, DateTime revokedAt, CancellationToken ct = default) =>
        DbSet
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt, revokedAt)
                .SetProperty(t => t.UpdatedAt, revokedAt), ct);
}
