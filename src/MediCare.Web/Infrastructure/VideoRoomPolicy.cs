using System.Security.Claims;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Web.Infrastructure;

// Shared rule for the video room page and the SignalR hub: only the appointment's own patient or doctor may join,
// and only online video consultations that are still active (Pending or Confirmed). The doctor must confirm a
// pending request before joining; the patient may still enter the waiting room while the request is pending.
public record VideoRoomDecision(bool IsOwner, string Role, string SelfName, string OtherName, bool IsOnline, bool IsActive,
    bool RequiresDoctorConfirmation = false)
{
    public bool CanJoin => IsOwner && IsOnline && IsActive && !RequiresDoctorConfirmation;

    public string? DenialReason => !IsOwner ? "You are not allowed to join this consultation."
        : !IsOnline ? "This appointment is an in-clinic visit, not a video consultation."
        : RequiresDoctorConfirmation ? "Confirm this appointment request before joining the video consultation."
        : !IsActive ? "This consultation is no longer active."
        : null;
}

public static class VideoRoomPolicy
{
    public static bool IsOnlineConsultation(AppointmentDto appointment) => appointment.Mode == ConsultationMode.Online;

    public static bool IsActiveOnlineConsultation(AppointmentDto appointment) =>
        appointment.Mode == ConsultationMode.Online &&
        appointment.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed;

    // The doctor can join only a confirmed online visit (the patient-facing side keeps the waiting room open).
    public static bool CanDoctorJoin(AppointmentDto appointment) =>
        IsActiveOnlineConsultation(appointment) && appointment.Status == AppointmentStatus.Confirmed;

    public static VideoRoomDecision Authorize(AppointmentDto appointment, ClaimsPrincipal user)
    {
        var isOnline = appointment.Mode == ConsultationMode.Online;
        var isActive = IsActiveOnlineConsultation(appointment);

        if (user.IsInRole(Roles.Patient) && user.GetPatientId() == appointment.PatientId)
            return new VideoRoomDecision(true, Roles.Patient, appointment.PatientName, appointment.DoctorName, isOnline, isActive);

        if (user.IsInRole(Roles.Doctor) && user.GetDoctorId() == appointment.DoctorId)
            return new VideoRoomDecision(true, Roles.Doctor, appointment.DoctorName, appointment.PatientName, isOnline, isActive,
                isOnline && isActive && appointment.Status == AppointmentStatus.Pending);

        return new VideoRoomDecision(false, "", "", "", isOnline, isActive);
    }
}
