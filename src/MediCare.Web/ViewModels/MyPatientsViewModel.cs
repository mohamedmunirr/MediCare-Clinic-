using MediCare.Data.Enums;

namespace MediCare.Web.ViewModels;

public record MyPatientItemViewModel(
    int PatientId,
    string PatientName,
    DateTime LastAppointment,
    AppointmentStatus LastStatus,
    int TotalAppointments
);

public record MyPatientsViewModel(
    IReadOnlyList<MyPatientItemViewModel> Patients
);