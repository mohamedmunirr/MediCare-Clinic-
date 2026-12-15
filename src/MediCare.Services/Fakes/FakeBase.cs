using MediCare.Services.Contracts.Common;

namespace MediCare.Services.Fakes;

public abstract class FakeBase
{
    protected static Task<ServiceResult<T>> Ok<T>(T data) => Task.FromResult(ServiceResult<T>.Ok(data));
    protected static Task<ServiceResult<T>> Fail<T>(string code, string? message = null) => Task.FromResult(ServiceResult<T>.Fail(code, message));
    protected static Task<ServiceResult> Ok() => Task.FromResult(ServiceResult.Ok());
    protected static Task<ServiceResult> Fail(string code, string? message = null) => Task.FromResult(ServiceResult.Fail(code, message));
    protected static PagedResult<T> Page<T>(IEnumerable<T> all, int page, int pageSize)
    {
        var list = all.ToList();
        return new PagedResult<T>(list.Skip((page - 1) * pageSize).Take(pageSize).ToList(), list.Count, page, pageSize);
    }
}
