using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ShadowVale.BLL.Interfaces;
using ShadowVale.BLL.Options;
using ShadowVale.DAL.Entities;

namespace ShadowVale.BLL.Services;

// Triển khai ITokenService, lấy cấu hình và thời hạn từ JwtOptions, thời gian từ TimeProvider. Các thao tác tạo token chạy trong bộ nhớ.
public class TokenService(IOptions<JwtOptions> options, TimeProvider time) : ITokenService
{
    // Claim names the API's JwtBearer setup reads back (NameClaimType / RoleClaimType)
    public const string RoleClaim = "role";
    public const string SessionClaim = "sid";

    private readonly JwtOptions _options = options.Value;
    private readonly JsonWebTokenHandler _handler = new();

    // Ký access JWT từ User đã đọc ở service, gồm claim sub, role và sid nếu có ID phiên.
    // Dùng khóa và cấu hình issuer/audience của JwtOptions, rồi trả token kèm thời điểm hết hạn UTC.
    public (string Token, DateTime ExpiresAt) CreateAccessToken(User user, Guid? sessionId = null)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var expiresAt = now.AddMinutes(_options.AccessTokenMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expiresAt,
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = user.Id.ToString(),
                [JwtRegisteredClaimNames.UniqueName] = user.Username,
                [JwtRegisteredClaimNames.Email] = user.Email,
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
                [RoleClaim] = user.Role.ToString()
            },
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Key)), SecurityAlgorithms.HmacSha256)
        };

        if (sessionId.HasValue) descriptor.Claims[SessionClaim] = sessionId.Value.ToString();

        return (_handler.CreateToken(descriptor), expiresAt);
    }

    // Sinh 64 byte ngẫu nhiên và mã hóa Base64Url. Trả token gốc cho client, hash để lưu và thời điểm hết hạn từ JwtOptions.
    public (string Token, string TokenHash, DateTime ExpiresAt) CreateRefreshToken()
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(64));
        var expiresAt = time.GetUtcNow().UtcDateTime.AddDays(_options.RefreshTokenDays);
        return (token, HashRefreshToken(token), expiresAt);
    }

    // Băm token thành chuỗi hex SHA-256 để AuthService lưu hoặc tra cứu bản ghi refresh_tokens.
    // Plain SHA-256 is enough here: the token is 512 random bits, so there is nothing to brute-force
    public string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
