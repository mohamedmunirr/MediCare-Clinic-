using MediCare.Data.Entities;
using MediCare.Data.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MediCare.Data.Seed;

// Reference data is always seeded. Demo data (users, doctors, patients, the small appointment set, payments) is
// seeded only when Database:SeedDemoData is true and the database has no users, doctors, patients or appointments yet.
// Everything comes from DemoData, the same source FakeStore reads, so the database and the Fakes show the same rows.
public static class DbSeeder
{
    // DEV ONLY. Every seeded demo account (admin, doctors, patients) signs in with this password.
    // Never enable Database:SeedDemoData outside local development.
    public const string DemoPassword = "Demo@12345";

    // Role names must match MediCare.Services.Contracts.Common.Roles. Data cannot reference Services, so they are literals.
    private static readonly (string Id, string Name)[] RoleSeeds =
    {
        ("role-patient", "Patient"),
        ("role-doctor", "Doctor"),
        ("role-admin", "Admin"),
    };

    public static async Task SeedAsync(ApplicationDbContext db, bool includeDemoData = false, CancellationToken ct = default)
    {
        await SeedReferenceDataAsync(db, ct);
        if (includeDemoData) await SeedDemoDataAsync(db, DateTime.UtcNow, ct);
    }

    private static async Task SeedReferenceDataAsync(ApplicationDbContext db, CancellationToken ct)
    {
        foreach (var (id, name) in RoleSeeds)
        {
            var normalized = name.ToUpperInvariant();
            if (!await db.Roles.AnyAsync(r => r.NormalizedName == normalized, ct))
                db.Roles.Add(new IdentityRole { Id = id, Name = name, NormalizedName = normalized, ConcurrencyStamp = id });
        }
        await db.SaveChangesAsync(ct);

        if (!await db.Specializations.AnyAsync(ct))
        {
            // Explicit ids so they match DemoData (and the Fakes) even on a database that had rows deleted.
            var specs = DemoData.Specializations.Select(s => new Specialization { Id = s.Id, Name = s.Name });
            await InsertWithIdsAsync(db, "Specializations", specs, ct);
        }

        if (!await db.ClinicSettings.AnyAsync(ct))
        {
            db.ClinicSettings.Add(new ClinicSettings
            {
                HeroImagePath = DemoData.DefaultHeroImagePath,
                SecondaryImagePath = DemoData.DefaultSecondaryImagePath
            });
            await db.SaveChangesAsync(ct);
        }
    }

    public static async Task SeedDemoDataAsync(ApplicationDbContext db, DateTime utcNow, CancellationToken ct = default)
    {
        var empty = !await db.Users.AnyAsync(ct) && !await db.DoctorProfiles.AnyAsync(ct)
                    && !await db.PatientProfiles.AnyAsync(ct) && !await db.Appointments.AnyAsync(ct);
        if (!empty) return;

        var data = DemoData.Create(utcNow);
        var hasher = new PasswordHasher<ApplicationUser>();
        var roleId = await db.Roles.ToDictionaryAsync(r => r.Name!, r => r.Id, ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // 1. Users and role links: admin first, then doctors, then patients.
        var users = new List<(ApplicationUser User, string Role)>
        {
            (NewUser(DemoData.AdminUserId, DemoData.AdminName, DemoData.AdminEmail, null, utcNow), "Admin")
        };
        users.AddRange(data.Doctors.Select(d => (NewUser(d.UserId, d.FullName, d.Email, d.Phone, utcNow), "Doctor")));
        users.AddRange(data.Patients.Select(p => (NewUser(p.UserId, p.FullName, p.Email, p.Phone, utcNow), "Patient")));
        foreach (var (user, _) in users) user.PasswordHash = hasher.HashPassword(user, DemoPassword);
        db.Users.AddRange(users.Select(u => u.User));
        await db.SaveChangesAsync(ct);
        db.UserRoles.AddRange(users.Select(u => new IdentityUserRole<string> { UserId = u.User.Id, RoleId = roleId[u.Role] }));
        await db.SaveChangesAsync(ct);

        // 2. Doctor profiles (ids 1..N, same as DemoData), their specialization and their working week.
        await InsertWithIdsAsync(db, "DoctorProfiles", data.Doctors.Select(d => new DoctorProfile
        {
            Id = d.Id,
            UserId = d.UserId,
            City = d.City,
            Hospital = d.Hospital,
            Bio = d.Bio,
            ConsultationFee = d.Fee,
            SlotMinutes = d.SlotMinutes,
            YearsExperience = d.YearsExperience,
            LicenseNumber = d.LicenseNumber,
            ProfileImagePath = d.ImagePath,
            Status = d.Status,
            CreatedAtUtc = utcNow
        }), ct);
        db.DoctorSpecializations.AddRange(data.Doctors.Select(d =>
            new DoctorSpecialization { DoctorId = d.Id, SpecializationId = d.SpecializationId, IsPrimary = true }));
        await db.SaveChangesAsync(ct);
        db.WorkingHourEntries.AddRange(data.Doctors.SelectMany(d => DemoData.Week.Select(w => new WorkingHours
        {
            DoctorId = d.Id,
            Day = w.Day,
            StartTime = w.From,
            EndTime = w.To,
            IsOff = w.IsOff
        })));
        await db.SaveChangesAsync(ct);

        // 3. Patient profiles.
        await InsertWithIdsAsync(db, "PatientProfiles", data.Patients.Select(p => new PatientProfile
        {
            Id = p.Id,
            UserId = p.UserId,
            DateOfBirth = p.DateOfBirth,
            Gender = p.Gender,
            BloodType = p.BloodType,
            Allergies = p.Allergies,
            IsActive = p.IsActive,
            CreatedAtUtc = utcNow
        }), ct);

        // 4. Appointments.
        await InsertWithIdsAsync(db, "Appointments", data.Appointments.Select(a => new Appointment
        {
            Id = a.Id,
            BookingReference = a.BookingReference,
            DoctorId = a.DoctorId,
            PatientId = a.PatientId,
            StartUtc = a.StartUtc,
            EndUtc = a.EndUtc,
            Status = a.Status,
            Type = a.Type,
            Mode = a.Mode,
            Reason = a.Reason,
            Fee = a.Fee,
            CancelReason = a.CancelReason,
            CreatedAtUtc = a.StartUtc < utcNow ? a.StartUtc.AddDays(-3) : utcNow
        }), ct);

        // 5. Payments: Paid for Completed, Pending for Pending/Confirmed, none for Cancelled/Rejected.
        db.Payments.AddRange(data.Appointments.Select(DemoData.PaymentFor).OfType<DemoPayment>().Select(p => new Payment
        {
            AppointmentId = p.AppointmentId,
            Amount = p.Amount,
            DueDateUtc = p.DueDateUtc,
            PaidAtUtc = p.PaidAtUtc,
            Method = p.Method,
            Status = p.Status,
            Type = PaymentType.ConsultationFee
        }));
        await db.SaveChangesAsync(ct);

        await tx.CommitAsync(ct);
    }

    private static ApplicationUser NewUser(string id, string fullName, string email, string? phone, DateTime utcNow) => new()
    {
        Id = id,
        UserName = email,
        NormalizedUserName = email.ToUpperInvariant(),
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        EmailConfirmed = true,
        SecurityStamp = Guid.NewGuid().ToString("N").ToUpperInvariant(),
        ConcurrencyStamp = Guid.NewGuid().ToString(),
        PhoneNumber = phone,
        LockoutEnabled = true,
        FullName = fullName,
        CreatedAtUtc = utcNow
    };

    private static readonly Dictionary<string, (string On, string Off)> IdentityInsertSql = new()
    {
        ["Specializations"] = ("SET IDENTITY_INSERT [Specializations] ON", "SET IDENTITY_INSERT [Specializations] OFF"),
        ["DoctorProfiles"] = ("SET IDENTITY_INSERT [DoctorProfiles] ON", "SET IDENTITY_INSERT [DoctorProfiles] OFF"),
        ["PatientProfiles"] = ("SET IDENTITY_INSERT [PatientProfiles] ON", "SET IDENTITY_INSERT [PatientProfiles] OFF"),
        ["Appointments"] = ("SET IDENTITY_INSERT [Appointments] ON", "SET IDENTITY_INSERT [Appointments] OFF"),
    };

    // Inserts rows with the ids DemoData gave them. On SQL Server this needs IDENTITY_INSERT, which only applies to the
    // connection that set it, so the connection is held open for the whole batch. Other providers (tests) accept explicit ids.
    private static async Task InsertWithIdsAsync<T>(ApplicationDbContext db, string table, IEnumerable<T> rows, CancellationToken ct) where T : class
    {
        db.Set<T>().AddRange(rows);
        if (!db.Database.IsSqlServer())
        {
            await db.SaveChangesAsync(ct);
            return;
        }

        // Table names cannot be SQL parameters, so only these fixed statements are ever run (no user input).
        if (!IdentityInsertSql.TryGetValue(table, out var sql)) throw new ArgumentOutOfRangeException(nameof(table), table, "Not a seeded identity table.");
        var (on, off) = sql;

        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlRawAsync(on, ct);
            await db.SaveChangesAsync(ct);
            await db.Database.ExecuteSqlRawAsync(off, ct);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}