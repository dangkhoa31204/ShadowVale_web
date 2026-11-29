namespace ShadowVale.BLL.DTOs.Common;

public enum ServiceErrorKind { Validation, NotFound, Conflict }

public sealed record ServiceError(ServiceErrorKind Kind, string Code, string Message,
    IReadOnlyDictionary<string, string[]>? Errors = null);

public sealed record ServiceResult<T>(T? Data, ServiceError? Error = null)
{
    // Tao ket qua thanh cong tu du lieu.
    public static implicit operator ServiceResult<T>(T data) => new(data);
    // Tao ket qua that bai tu loi nghiep vu.
    public static implicit operator ServiceResult<T>(ServiceError error) => new(default, error);
}
