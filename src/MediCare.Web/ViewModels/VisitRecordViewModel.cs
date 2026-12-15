namespace MediCare.Web.ViewModels;

public class VisitRecordViewModel
{
    public int AppointmentId { get; set; }

    public int PatientId { get; set; }

    public string PatientName { get; set; } = string.Empty;

    public string? Symptoms { get; set; }

    public string Diagnosis { get; set; } = string.Empty;

    public string? TreatmentNotes { get; set; }
}