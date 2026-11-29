namespace ShadowVale.BLL.Exceptions;

public class NotFoundException : AppException
{
    // Tao loi khong tim thay ban ghi.
    public NotFoundException(string message) : base(message) { }

    // Tao loi khong tim thay ban ghi.
    public NotFoundException(string entityName, object key)
        : base($"{entityName} '{key}' was not found.") { }
}
