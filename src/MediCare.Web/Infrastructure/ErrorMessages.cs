using MediCare.Services.Contracts.Common;

namespace MediCare.Web.Infrastructure;

// Owner: Ashraf. Maps ServiceResult.ErrorCode to text a user can act on. Services may add their own Message,
// which wins when present because it is more specific.
public static class ErrorMessages
{
    private static readonly Dictionary<string, string> Map = new()
    {
        [ErrorCodes.NotFound] = "We could not find that item. It may have been removed.",
        [ErrorCodes.Invalid] = "Some of the details are not valid. Check them and try again.",
        [ErrorCodes.NotAllowed] = "You do not have permission to do that.",
        [ErrorCodes.SlotTaken] = "That time was just booked by someone else. Pick another time.",
        [ErrorCodes.OutsideWorkingHours] = "That time is outside the doctor's working hours.",
        [ErrorCodes.DoctorOnVacation] = "The doctor is away on that day. Pick another date.",
        [ErrorCodes.InvalidFile] = "That file type or size is not allowed.",
        [ErrorCodes.InvalidState] = "This action is not possible in the item's current state.",
    };

    public const string Fallback = "Something went wrong. Please try again.";

    public static string For(string? code) => code is not null && Map.TryGetValue(code, out var m) ? m : Fallback;

    public static string For(ServiceResult result) => string.IsNullOrWhiteSpace(result.Message) ? For(result.ErrorCode) : result.Message!;
}
