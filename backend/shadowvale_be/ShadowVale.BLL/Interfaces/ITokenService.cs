using ShadowVale.DAL.Entities;

namespace ShadowVale.BLL.Interfaces;

// AuthService gọi hợp đồng này để ký access JWT, tạo refresh token và băm refresh token trước khi tra hoặc lưu phiên.
public interface ITokenService
{
    (string Token, DateTime ExpiresAt) CreateAccessToken(User user, Guid? sessionId = null);

    // Token goes to the client, TokenHash goes to the database
    (string Token, string TokenHash, DateTime ExpiresAt) CreateRefreshToken();

    string HashRefreshToken(string token);
}
