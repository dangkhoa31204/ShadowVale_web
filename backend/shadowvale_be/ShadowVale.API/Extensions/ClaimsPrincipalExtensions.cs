using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ShadowVale.API.Extensions;

public static class ClaimsPrincipalExtensions
{
    // Đọc claim sub của JWT đã xác thực và chuyển thành Guid. Controller dùng ID này để nhận diện người đang thao tác.
    public static Guid GetUserId(this ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? throw new InvalidOperationException("Authenticated principal has no 'sub' claim."));
}
