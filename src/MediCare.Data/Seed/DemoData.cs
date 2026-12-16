using MediCare.Data.Enums;

namespace MediCare.Data.Seed;

// ONE source of demo data. DbSeeder writes it to the database and FakeStore (MediCare.Services) reads it,
// so switching a Features:UseFakeXxx flag does not change what the screens show.
// Plain records on purpose: this project cannot reference the Services DTOs.

public record DemoSpecialization(int Id, string Name);

public record DemoDoctor(int Id, string FullName, int SpecializationId, string City, decimal Fee, DoctorStatus Status)
{
    public string UserId => "doc-user-" + Id;
    public string Email => FullName.Replace("Dr. ", "").ToLowerInvariant().Replace(' ', '.') + "@medicare.local";
    public string Hospital => DemoData.Hospital;
    public string Bio => DemoData.Bio;
    public int SlotMinutes => 30;
    public int YearsExperience => 8 + Id;
    public string LicenseNumber => "LIC-" + (55000 + Id);
    public string Phone => "+20 111 000 00" + Id.ToString("00");

    // Default images copied from App_Data/uploads/doctors into wwwroot/images/defaults/doctors/.
    public string? ImagePath => Id switch
    {
        1 => "/images/defaults/doctors/doctor-1.png",
        >= 2 and <= 6 => $"/images/defaults/doctors/doctor-{Id}.jpg",
        _ => null
    };
}

public record DemoPatient(int Id, string FullName, string BloodType, string? Allergies, bool IsActive)
{
    public string UserId => "pat-user-" + Id;
    public string Email => FullName.Split(' ')[0].ToLowerInvariant() + "@example.com";
    public string Phone => "+20 100 000 00" + Id.ToString("00");
    // Spread over 20 to 73 years old so the admin demographics chart has every age band.
    public DateOnly DateOfBirth => new(1950 + Id * 7 % 60, 3, 12);
    public string Gender => Id is 2 or 3 or 5 or 7 or 8 or 10 or 12 or 13 ? "Female" : "Male";
}

public record DemoAppointment(int Id, int DoctorId, int PatientId, DateTime StartUtc, int SlotMinutes, AppointmentStatus Status,
    AppointmentType Type, string Reason, decimal Fee, string? CancelReason)
{
    public string BookingReference => "MC-" + (10000 + Id);
    public DateTime EndUtc => StartUtc.AddMinutes(SlotMinutes);
}

public record DemoPayment(int AppointmentId, decimal Amount, DateTime DueDateUtc, DateTime? PaidAtUtc, PaymentMethod Method, PaymentStatus Status);

public record DemoDayHours(DayOfWeek Day, TimeSpan From, TimeSpan To, bool IsOff);

public record DemoDataSet(
    IReadOnlyList<DemoSpecialization> Specializations,
    IReadOnlyList<DemoDoctor> Doctors,
    IReadOnlyList<DemoPatient> Patients,
    IReadOnlyList<DemoAppointment> Appointments);

public static class DemoData
{
    public const string Hospital = "Mansoura University Hospital";
    public const string Bio = "Experienced specialist offering in-clinic visits and follow-up reviews.";

    public const string AdminUserId = "dev-admin";
    public const string AdminName = "Clinic Admin";
    public const string AdminEmail = "admin@medicare.local";

    // Default images copied from App_Data/uploads/home into wwwroot/images/defaults/home/.
    public const string DefaultHeroImagePath = "/images/defaults/home/hero.jpg";
    public const string DefaultSecondaryImagePath = "/images/defaults/home/secondary.jpg";

    // Sunday to Thursday 09:00-17:00, Friday and Saturday off. Same week for every doctor.
    // Fake simplification kept on purpose: these hours are treated as UTC, like FakeAvailabilityService does.
    public static readonly IReadOnlyList<DemoDayHours> Week = new[]
    {
        new DemoDayHours(DayOfWeek.Sunday, TimeSpan.FromHours(9), TimeSpan.FromHours(17), false),
        new DemoDayHours(DayOfWeek.Monday, TimeSpan.FromHours(9), TimeSpan.FromHours(17), false),
        new DemoDayHours(DayOfWeek.Tuesday, TimeSpan.FromHours(9), TimeSpan.FromHours(17), false),
        new DemoDayHours(DayOfWeek.Wednesday, TimeSpan.FromHours(9), TimeSpan.FromHours(17), false),
        new DemoDayHours(DayOfWeek.Thursday, TimeSpan.FromHours(9), TimeSpan.FromHours(17), false),
        new DemoDayHours(DayOfWeek.Friday, TimeSpan.Zero, TimeSpan.Zero, true),
        new DemoDayHours(DayOfWeek.Saturday, TimeSpan.Zero, TimeSpan.Zero, true),
    };

    // Reference data: also seeded when demo data is off, so ids 1-4 always match the Fakes.
    public static readonly IReadOnlyList<DemoSpecialization> Specializations = new[]
    {
        new DemoSpecialization(1, "Cardiology"),
        new DemoSpecialization(2, "Dermatology"),
        new DemoSpecialization(3, "Pediatrics"),
        new DemoSpecialization(4, "Orthopedics"),
    };

    // Paid for Completed (paid when the visit ended), Pending for Pending/Confirmed (due at the visit), none for
    // Cancelled/Rejected. Method alternates cash/card so the admin screens have both.
    public static DemoPayment? PaymentFor(DemoAppointment a) => a.Status switch
    {
        AppointmentStatus.Completed => new DemoPayment(a.Id, a.Fee, a.StartUtc, a.EndUtc, Method(a), PaymentStatus.Paid),
        AppointmentStatus.Pending or AppointmentStatus.Confirmed => new DemoPayment(a.Id, a.Fee, a.StartUtc, null, Method(a), PaymentStatus.Pending),
        _ => null
    };

    private static PaymentMethod Method(DemoAppointment a) => a.Id % 3 == 0 ? PaymentMethod.Card : PaymentMethod.Cash;

    private static readonly string[] Reasons =
    {
        "Routine check", "Follow-up", "Blood pressure review", "Chest discomfort", "Skin allergy", "Headache",
        "Back pain", "Test results review", "Prescription renewal", "Second opinion"
    };

    // Same input day gives the same data (fixed random seed), so the database and the Fakes match when both are
    // created on the same day. The window is the current month plus the 11 before it (12 months).
    public static DemoDataSet Create(DateTime utcNow)
    {
        var today = DateTime.SpecifyKind(utcNow.Date, DateTimeKind.Utc);

        var specializations = Specializations.ToList();

        // Ids 1-7 are unchanged from the original Fake data. 8 is Rejected and 9 is Suspended so the admin
        // doctor screen has every status to filter on. Only Approved doctors get appointments.
        var doctors = new List<DemoDoctor>
        {
            new DemoDoctor(1, "Dr. Salma Hassan", 1, "Mansoura", 450m, DoctorStatus.Approved),
            new DemoDoctor(2, "Dr. Nour El-Din", 3, "Mansoura", 300m, DoctorStatus.Approved),
            new DemoDoctor(3, "Dr. Hana Mostafa", 2, "Mansoura", 320m, DoctorStatus.Approved),
            new DemoDoctor(4, "Dr. Youssef Adel", 1, "Cairo", 550m, DoctorStatus.Approved),
            new DemoDoctor(5, "Dr. Omar Nabil", 2, "Cairo", 350m, DoctorStatus.Approved),
            new DemoDoctor(6, "Dr. Mariam Fathy", 4, "Alexandria", 500m, DoctorStatus.Approved),
            new DemoDoctor(7, "Dr. Karim Zaki", 4, "Cairo", 600m, DoctorStatus.Pending),
            new DemoDoctor(8, "Dr. Mostafa Reda", 4, "Alexandria", 480m, DoctorStatus.Rejected),
            new DemoDoctor(9, "Dr. Tamer Wahba", 1, "Alexandria", 520m, DoctorStatus.Suspended),
        };

        // Ids 1-6 are unchanged from the original Fake data. Patient 6 has access suspended.
        var patients = new List<DemoPatient>
        {
            new DemoPatient(1, "Ahmed Mansour", "A+", "Penicillin", true),
            new DemoPatient(2, "Lisa Holloway", "A-", "Latex", true),
            new DemoPatient(3, "Diane Cruz", "A+", "Penicillin", true),
            new DemoPatient(4, "Jakub Tucker", "B+", null, true),
            new DemoPatient(5, "Tiffany Fowler", "O+", null, true),
            new DemoPatient(6, "Andre Merritt", "A-", "Latex", false),
            new DemoPatient(7, "Rania Khaled", "B-", null, true),
            new DemoPatient(8, "Sara Nabil", "AB+", "Pollen", true),
            new DemoPatient(9, "Omar Sherif", "O-", null, true),
            new DemoPatient(10, "Mona Adel", "A+", "Dust", true),
            new DemoPatient(11, "Karim Hosny", "B+", null, true),
            new DemoPatient(12, "Hend Ayman", "O+", "Penicillin", true),
            new DemoPatient(13, "Yara Salem", "A-", null, true),
            new DemoPatient(14, "Tarek Fouad", "AB-", null, true),
        };

        var appointments = new List<DemoAppointment>();

        // Ids 1-7: the hand-made set the UI was built against (relative to tomorrow), unchanged.
        var tomorrow = today.AddDays(1);
        void Crafted(int id, int doctorId, int patientId, int dayOffset, int hour, AppointmentStatus status, string reason)
        {
            var doctor = doctors.First(d => d.Id == doctorId);
            appointments.Add(new DemoAppointment(id, doctorId, patientId, tomorrow.AddDays(dayOffset).AddHours(hour), doctor.SlotMinutes,
                status, AppointmentType.Consultation, reason, doctor.Fee,
                status == AppointmentStatus.Cancelled ? "Cancelled by the patient" : null));
        }
        Crafted(1, 1, 1, 0, 10, AppointmentStatus.Confirmed, "Blood pressure review");
        Crafted(2, 2, 1, 5, 13, AppointmentStatus.Pending, "Routine check");
        Crafted(3, 1, 2, 0, 11, AppointmentStatus.Pending, "Chest discomfort");
        Crafted(4, 1, 3, 1, 9, AppointmentStatus.Pending, "ECG review");
        Crafted(5, 1, 4, 2, 11, AppointmentStatus.Confirmed, "Follow-up");
        Crafted(6, 3, 5, -5, 12, AppointmentStatus.Completed, "Skin allergy");
        Crafted(7, 5, 6, -3, 10, AppointmentStatus.Cancelled, "Consultation");

        // Id 8 onward: 12 months of generated history. 6 appointments in the oldest month, 1 more each month
        // after that, so the admin chart shows a rising trend while limiting past appointments to 10 per patient.
        const int maxPastPerPatient = 10;
        var taken = new HashSet<(int DoctorId, DateTime StartUtc)>(appointments.Select(a => (a.DoctorId, a.StartUtc)));
        var pastCounts = patients.ToDictionary(p => p.Id, _ => 0);
        foreach (var a in appointments.Where(a => a.StartUtc < today))
            pastCounts[a.PatientId]++;
        var approved = doctors.Where(d => d.Status == DoctorStatus.Approved).ToList();
        var activePatients = patients.Where(p => p.IsActive).ToList();
        var rng = new Random(20261201);
        var nextId = appointments.Count + 1;
        var firstMonth = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-11);

        for (var m = 0; m < 12; m++)
        {
            var monthStart = firstMonth.AddMonths(m);
            var workingDays = Enumerable.Range(0, DateTime.DaysInMonth(monthStart.Year, monthStart.Month))
                .Select(i => monthStart.AddDays(i))
                .Where(d => d.DayOfWeek != DayOfWeek.Friday && d.DayOfWeek != DayOfWeek.Saturday && d != today)
                .ToList();
            var count = 6 + m;

            for (var k = 0; k < count; k++)
            {
                for (var attempt = 0; attempt < 200; attempt++)
                {
                    var doctor = approved[rng.Next(approved.Count)];
                    var start = workingDays[rng.Next(workingDays.Count)].AddMinutes(9 * 60 + 30 * rng.Next(16));   // 09:00 to 16:30
                    if (!taken.Add((doctor.Id, start))) continue;

                    var past = start < today;
                    var pool = past
                        ? patients.Where(p => pastCounts[p.Id] < maxPastPerPatient).ToList()
                        : activePatients;
                    if (pool.Count == 0) break;
                    var patient = pool[rng.Next(pool.Count)];

                    AppointmentStatus status;
                    string? cancelReason = null;
                    if (past)
                    {
                        pastCounts[patient.Id]++;
                        var r = rng.NextDouble();
                        if (r < 0.80) status = AppointmentStatus.Completed;
                        else if (r < 0.92) { status = AppointmentStatus.Cancelled; cancelReason = "Cancelled by the patient"; }
                        else { status = AppointmentStatus.Rejected; cancelReason = "Doctor unavailable at this time"; }
                    }
                    else status = rng.NextDouble() < 0.4 ? AppointmentStatus.Pending : AppointmentStatus.Confirmed;

                    var t = rng.NextDouble();
                    var type = t < 0.75 ? AppointmentType.Consultation : t < 0.97 ? AppointmentType.FollowUp : AppointmentType.Emergency;

                    appointments.Add(new DemoAppointment(nextId++, doctor.Id, patient.Id, start, doctor.SlotMinutes, status, type,
                        Reasons[rng.Next(Reasons.Length)], doctor.Fee, cancelReason));
                    break;
                }
            }
        }

        return new DemoDataSet(specializations, doctors, patients, appointments);
    }
}