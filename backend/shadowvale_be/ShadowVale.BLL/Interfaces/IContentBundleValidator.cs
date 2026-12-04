using System.Text.Json.Nodes;
using ShadowVale.BLL.DTOs.Content;

namespace ShadowVale.BLL.Interfaces;

// ContentVersionService gọi qua interface này để kiểm tra bundle. Kết quả gồm đường dẫn và thông báo cho từng lỗi.
public interface IContentBundleValidator
{
    IReadOnlyList<ContentValidationIssue> Validate(JsonObject bundle);
}
