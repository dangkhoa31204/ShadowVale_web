using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShadowVale.BLL.DTOs.Meta;
using ShadowVale.BLL.Interfaces;

namespace ShadowVale.API.Controllers;

[ApiController]
[Route("api/meta")]
[Authorize]
public class MetaController(IMetaService meta) : ControllerBase
{
    // Trả EnumsDto cho bộ lọc và danh sách lựa chọn trên web quản trị. JWT hợp lệ cho phép gọi IMetaService để đọc enum trong mã.
    [HttpGet("enums")]
    public ActionResult<EnumsDto> GetEnums() => Ok(meta.GetEnums());
}
