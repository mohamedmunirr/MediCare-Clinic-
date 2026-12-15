namespace MediCare.Data.Entities;

// Owner: Natalie
public class Specialization
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public ICollection<DoctorSpecialization> DoctorSpecializations { get; set; } = new List<DoctorSpecialization>();
}

public class ClinicSettings
{
    public int Id { get; set; }
    public string ClinicName { get; set; } = "MediCare Clinic";
    public int DefaultSlotMinutes { get; set; } = 30;
    public int ReminderHours { get; set; } = 24;
    public bool SmsEnabled { get; set; } = true;
    public bool EmailEnabled { get; set; } = true;
    public bool ApproveDoctorsManually { get; set; } = true;
    public bool AllowDarkMode { get; set; } = true;
    public string? HeroImagePath { get; set; }
    public string? SecondaryImagePath { get; set; }
}
