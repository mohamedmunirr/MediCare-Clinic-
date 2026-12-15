namespace MediCare.Services.Contracts.Common;

public class ServiceResult
{
    public bool Success { get; init; }
    public string? ErrorCode { get; init; }
    public string? Message { get; init; }
    public static ServiceResult Ok() => new() { Success = true };
    public static ServiceResult Fail(string code, string? message = null) => new() { Success = false, ErrorCode = code, Message = message };
}

public class ServiceResult<T> : ServiceResult
{
    public T? Data { get; init; }
    public static ServiceResult<T> Ok(T data) => new() { Success = true, Data = data };
    public new static ServiceResult<T> Fail(string code, string? message = null) => new() { Success = false, ErrorCode = code, Message = message };
}

public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

// Fixed error codes shared by all features. The UI maps each code to a friendly message.
public static class ErrorCodes
{
    public const string NotFound = "NotFound";
    public const string Invalid = "Invalid";
    public const string NotAllowed = "NotAllowed";
    public const string SlotTaken = "SlotTaken";
    public const string OutsideWorkingHours = "OutsideWorkingHours";
    public const string DoctorOnVacation = "DoctorOnVacation";
    public const string InvalidFile = "InvalidFile";
    public const string InvalidState = "InvalidState";
}

public static class Roles
{
    public const string Patient = "Patient";
    public const string Doctor = "Doctor";
    public const string Admin = "Admin";
}
