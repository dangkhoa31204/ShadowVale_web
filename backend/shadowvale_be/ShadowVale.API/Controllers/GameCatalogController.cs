using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShadowVale.BLL.Constants;
using ShadowVale.BLL.Services;

namespace ShadowVale.API.Controllers;

// API cho màn hình danh mục Unity của Designer. GameCatalogService đọc snapshot trong assembly và dùng IGameContentRepository khi đối chiếu với bản đã phát hành.
[ApiController]
[Route("api/game-catalog")]
[Authorize(Roles = AppRoles.Designer)]
public class GameCatalogController(GameCatalogService catalog) : ControllerBase
{
    // Tra snapshot Unity doc tu tep nguon.
    // Gọi GetSnapshot để lấy JSON catalog đóng gói trong ShadowVale.BLL và trả HTTP 200.
    [HttpGet]
    public ActionResult<JsonElement> Get() => Ok(JsonSerializer.SerializeToElement(GameCatalogService.GetSnapshot()));

    // Doi chieu snapshot Unity voi ban Published.
    // Gọi ComparePublishedAsync để đọc bản đang phát hành và trả JSON gồm trạng thái đối chiếu cùng danh sách chênh lệch.
    [HttpGet("comparison")]
    public async Task<ActionResult<JsonElement>> Comparison(CancellationToken ct) =>
        Ok(JsonSerializer.SerializeToElement(await catalog.ComparePublishedAsync(ct)));
}
