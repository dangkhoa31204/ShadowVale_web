using Microsoft.EntityFrameworkCore;
using ShadowVale.DAL.Data;
using ShadowVale.DAL.Entities;
using ShadowVale.DAL.Repositories.Interfaces;

namespace ShadowVale.DAL.Repositories;

public class RefreshTokenRepository(ShadowValeDbContext context)
    : GenericRepository<RefreshToken>(context), IRefreshTokenRepository
{
    // Kiem tra phien con han va chua bi thu hoi.
    public Task<bool> IsSessionActiveAsync(Guid sessionId, Guid userId, DateTime now, CancellationToken ct = default) =>
        DbSet.AsNoTracking().AnyAsync(t => t.Id == sessionId && t.UserId == userId &&
            t.RevokedAt == null && t.ExpiresAt > now, ct);
    // Tim refresh token theo hash va nap nguoi dung.
    public Task<RefreshToken?> GetByHashWithUserAsync(string tokenHash, CancellationToken ct = default) =>
        DbSet.Include(t => t.User).FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    // Thu hoi toan bo refresh token cua tai khoan.
    public Task RevokeAllForUserAsync(Guid userId, DateTime revokedAt, CancellationToken ct = default) =>
        DbSet
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt, revokedAt)
                .SetProperty(t => t.UpdatedAt, revokedAt), ct);
}
