using MediCare.Services.Contracts.Common;

namespace MediCare.Web.Infrastructure;

// One place that turns service error codes into messages for patients.
public static class BookingMessages
{
    // Services may supply a more specific message (for example about the chosen mode or payment method).
    public static string For(ServiceResult result) =>
        string.IsNullOrWhiteSpace(result.Message) ? For(result.ErrorCode) : result.Message!;

    public static string For(string? code) => code switch
    {
        ErrorCodes.SlotTaken => "Sorry, that time was just booked. Please pick another slot.",
        ErrorCodes.OutsideWorkingHours => "That time is outside the doctor's working hours.",
        ErrorCodes.DoctorOnVacation => "The doctor is on vacation that day. Please pick another day.",
        ErrorCodes.NotAllowed => "You are not allowed to do that.",
        ErrorCodes.NotFound => "We could not find that doctor or appointment.",
        ErrorCodes.InvalidState => "This appointment can no longer be changed.",
        ErrorCodes.Invalid => "Please check the time you selected and try again.",
        _ => "Something went wrong. Please try again."
    };
}
