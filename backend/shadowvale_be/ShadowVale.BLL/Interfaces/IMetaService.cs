using ShadowVale.BLL.DTOs.Meta;

namespace ShadowVale.BLL.Interfaces;

// MetaController dùng hợp đồng này để lấy giá trị enum cho các màn hình quản trị.
public interface IMetaService
{
    EnumsDto GetEnums();
}
