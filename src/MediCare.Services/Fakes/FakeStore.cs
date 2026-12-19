using MediCare.Data.Enums;
using MediCare.Data.Seed;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Fakes;

// In-memory demo data shared by all Fakes (singleton). Replaced feature by feature as real services arrive.
public class FakeStore
{
    public object Lock { get; } = new();
    public List<SpecializationDto> Specs { get; } = new();
    public List<DoctorProfileDto> Doctors { get; } = new();
    public Dictionary<int, DemoDoctor> DemoDoctors { get; } = new();
    public Dictionary<int, ScheduleDto> Schedules { get; } = new();
    public List<PatientProfileDto> Patients { get; } = new();
    public List<FakeAccountRecord> Accounts { get; } = new();
    public List<AppointmentDto> Appointments { get; } = new();
    public List<PaymentDto> Payments { get; } = new();
    public List<(string UserId, NotificationDto Item)> Notifications { get; } = new();
    public Dictionary<string, NotificationPreferenceDto> Preferences { get; } = new();
    public List<MedicalRecordDto> Records { get; } = new();
    public List<PrescriptionDto> Prescriptions { get; } = new();
    public Dictionary<int, byte[]> Documents { get; } = new();
    public Dictionary<int, string?> CancelReasons { get; } = new();
    public ClinicSettingsDto Settings { get; set; } = new("MediCare Clinic", 30, 24, true, true, true, true);
    public int NextId = 1000;

    public FakeStore() : this(DateTime.UtcNow) { }

    // Built from DemoData, the same source DbSeeder writes to the database, so Fake and real services show the same rows.
    public FakeStore(DateTime utcNow)
    {
        var data = DemoData.Create(utcNow);

        foreach (var sp in data.Specializations) Specs.Add(new SpecializationDto(sp.Id, sp.Name, 0));

        foreach (var d in data.Doctors)
        {
            DemoDoctors[d.Id] = d;
            Doctors.Add(new DoctorProfileDto(d.Id, d.UserId, d.FullName, d.SpecializationId, Specs.First(x => x.Id == d.SpecializationId).Name,
                d.City, d.Hospital, d.Bio, d.Fee, d.SlotMinutes, d.Status, d.YearsExperience));
        }

        var week = DemoData.Week.Select(w => new DayHoursDto(w.Day, w.From, w.To, w.IsOff)).ToList();
        foreach (var d in Doctors) Schedules[d.Id] = new ScheduleDto(d.Id, d.SlotMinutes, week, new List<VacationDto>());

        foreach (var p in data.Patients)
            Patients.Add(new PatientProfileDto(p.Id, p.UserId, p.FullName, p.Email, p.Phone, p.DateOfBirth, p.BloodType, p.Allergies, null, p.IsActive) { Gender = p.Gender });

        // Demo-only credentials for the temporary Login page (Malak). User ids match DemoData so Notification FKs hold.
        Accounts.Add(new FakeAccountRecord("pat-user-1", "Ahmed Mansour", "ahmed@example.com", "+20 100 000 0001",
            Roles.Patient, FakePasswordHasher.Hash("Patient123!"), PatientId: 1));
        Accounts.Add(new FakeAccountRecord("doc-user-1", "Dr. Salma Hassan", "salma@example.com", "+20 100 000 0002",
            Roles.Doctor, FakePasswordHasher.Hash("Doctor123!"), DoctorId: 1, LicenseNumber: "EG-MED-1001"));
        Accounts.Add(new FakeAccountRecord(DemoData.AdminUserId, "MediCare Admin", "admin@medicare.test", "+20 100 000 0003",
            Roles.Admin, FakePasswordHasher.Hash("Admin123!")));
        Accounts.Add(new FakeAccountRecord("doc-user-7", "Dr. Karim Zaki", "karim@example.com", "+20 100 000 0007",
            Roles.Doctor, FakePasswordHasher.Hash("Karim123!"), DoctorId: 7, LicenseNumber: "EG-MED-2007"));

        foreach (var a in data.Appointments)
        {
            var d = Doctors.First(x => x.Id == a.DoctorId);
            var p = Patients.First(x => x.Id == a.PatientId);
            Appointments.Add(new AppointmentDto(a.Id, a.BookingReference, d.Id, d.FullName, d.Specialty, p.Id, p.FullName,
                a.StartUtc, a.EndUtc, a.Status, a.Type, a.Reason, a.Fee, a.Mode));
            if (a.CancelReason is not null) CancelReasons[a.Id] = a.CancelReason;
        }

        // Payments follow the same DemoData rule as DbSeeder: Paid for Completed, Pending for Pending/Confirmed.
        var paymentId = 1;
        foreach (var p in data.Appointments.Select(DemoData.PaymentFor).OfType<DemoPayment>())
            Payments.Add(new PaymentDto(paymentId++, p.AppointmentId, p.Amount, p.DueDateUtc, p.PaidAtUtc, p.Method, p.Status, PaymentType.ConsultationFee));

        // New ids made by the Fakes start above every seeded id.
        NextId = Math.Max(1000, Appointments.Max(a => a.Id) + 1);

        foreach (var p in Patients) Preferences["pat-user-" + p.Id] = new NotificationPreferenceDto(true, true, true, true);
        Notifications.Add(("pat-user-1", new NotificationDto(1, NotificationType.AppointmentConfirmed, "Appointment confirmed",
            "Dr. Salma Hassan confirmed your visit.", "/Appointments/Details/1", false, DateTime.UtcNow.AddMinutes(-2))));
        Notifications.Add(("doc-user-1", new NotificationDto(2, NotificationType.AppointmentBooked, "New booking request",
            "A patient requested a new appointment.", "/Dashboard/Doctor", false, DateTime.UtcNow.AddMinutes(-10))));
        RefreshSpecCounts();
    }

    public void RefreshSpecCounts()
    {
        for (var i = 0; i < Specs.Count; i++)
            Specs[i] = Specs[i] with { DoctorCount = Doctors.Count(d => d.SpecializationId == Specs[i].Id) };
    }
}
