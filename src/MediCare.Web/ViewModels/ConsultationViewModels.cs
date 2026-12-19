namespace MediCare.Web.ViewModels;

// Online video room for one appointment. SelfRole is "Patient" or "Doctor"; OtherName is the person on the other side.
public record VideoRoomViewModel(int AppointmentId, string BookingReference, string SelfRole, string SelfName,
    string OtherName, string LocalTime, string BackUrl, int PatientId = 0);
