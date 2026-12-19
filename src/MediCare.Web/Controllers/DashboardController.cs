using System.Globalization;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

[Authorize]
public class DashboardController : Controller
{
    private readonly IPatientService _patients;
    private readonly IDoctorProfileService _doctorProfiles;
    private readonly IWorkingHoursService _workingHours;
    private readonly IAppointmentService _appointments;
    private readonly IPaymentService _payments;
    private readonly IImageStorage _imageStorage;
    private readonly IClinicClock _clock;
    private readonly IMedicalRecordService _medicalRecords;

    public DashboardController(
        IPatientService patients,
        IDoctorProfileService doctorProfiles,
        IWorkingHoursService workingHours,
        IAppointmentService appointments,
        IPaymentService payments,
        IImageStorage imageStorage,
        IClinicClock clock,
        IMedicalRecordService medicalRecords)
    {
        _patients = patients;
        _doctorProfiles = doctorProfiles;
        _workingHours = workingHours;
        _appointments = appointments;
        _payments = payments;
        _imageStorage = imageStorage;
        _clock = clock;
        _medicalRecords = medicalRecords;
    }

    public IActionResult Index()
    {
        if (User.IsInRole(Roles.Patient))
            return RedirectToAction("Index", "Home");

        if (User.IsInRole(Roles.Doctor))
            return RedirectToAction(nameof(Doctor));

        if (User.IsInRole(Roles.Admin))
            return RedirectToAction("Index", "AdminOverview");

        return RedirectToAction("Login", "Account");
    }

    [Authorize(Roles = Roles.Patient)]
    public IActionResult Patient() => RedirectToAction("Index", "Home");

    [Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> Doctor(CancellationToken ct)
    {
        var userId = User.GetUserId();

        if (string.IsNullOrWhiteSpace(userId))
            return RedirectToAction("Login", "Account");

        var profileResult = await _doctorProfiles.GetByUserIdAsync(userId, ct);

        if (!profileResult.Success || profileResult.Data is null)
            return NotFound("Doctor profile was not found.");

        var profile = profileResult.Data;
        var appointments = await _appointments.GetForDoctorAsync(profile.Id, ct: ct);
        var payments = await _payments.GetForAppointmentsAsync(appointments.Select(a => a.Id), ct);
        var schedule = await _workingHours.GetScheduleAsync(profile.Id, ct);

        var now = _clock.UtcNow;
        var clinicNow = _clock.ToClinicTime(now);
        var today = DateOnly.FromDateTime(clinicNow);
        var pending = appointments
            .Where(a => a.Status == AppointmentStatus.Pending)
            .OrderBy(a => a.StartUtc)
            .ToList();

        var upNextAppointment = appointments
            .Where(a => a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed && a.EndUtc > now)
            .OrderBy(a => a.StartUtc)
            .FirstOrDefault();

        DoctorDashboardUpNextViewModel? upNext = null;
        if (upNextAppointment is not null)
        {
            var patientResult = await _patients.GetProfileAsync(upNextAppointment.PatientId, ct);
            var patient = patientResult.Success ? patientResult.Data : null;
            var localStart = _clock.ToClinicTime(upNextAppointment.StartUtc);

            var subtitleParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(patient?.Gender))
                subtitleParts.Add(patient!.Gender!);
            if (patient?.DateOfBirth is DateOnly dob)
                subtitleParts.Add(Age(dob, today).ToString(CultureInfo.InvariantCulture));
            subtitleParts.Add(TypeLabel(upNextAppointment.Type));

            var lastVisitLabel = await BuildLastVisitLabelAsync(profile.Id, upNextAppointment.PatientId, now, ct);

            upNext = new DoctorDashboardUpNextViewModel(
                upNextAppointment.Id,
                upNextAppointment.PatientId,
                patient?.FullName ?? upNextAppointment.PatientName,
                (patient?.FullName ?? upNextAppointment.PatientName).Initials(),
                string.Join(" · ", subtitleParts),
                string.IsNullOrWhiteSpace(patient?.BloodType) ? "—" : patient!.BloodType!,
                string.IsNullOrWhiteSpace(patient?.Allergies) ? "None known" : patient!.Allergies!,
                string.IsNullOrWhiteSpace(patient?.Phone) ? "Not provided" : patient!.Phone!,
                localStart.ToString("HH:mm", CultureInfo.InvariantCulture),
                $"{RelativeDay(localStart, clinicNow)} · {localStart.ToString("HH:mm", CultureInfo.InvariantCulture)}",
                ModeLabel(upNextAppointment),
                upNextAppointment.Mode == ConsultationMode.Online,
                VideoRoomPolicy.CanDoctorJoin(upNextAppointment),
                upNextAppointment.Status == AppointmentStatus.Confirmed,
                string.IsNullOrWhiteSpace(upNextAppointment.Reason) ? "Consultation" : upNextAppointment.Reason!.Trim(),
                lastVisitLabel);
        }

        var todaySchedule = appointments
            .Where(a => a.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.Rejected)
                        && _clock.ToClinicTime(a.StartUtc).Date == clinicNow.Date)
            .OrderBy(a => a.StartUtc)
            .Select(a =>
            {
                var localStart = _clock.ToClinicTime(a.StartUtc);
                var localEnd = _clock.ToClinicTime(a.EndUtc);
                var reason = string.IsNullOrWhiteSpace(a.Reason) ? "Consultation" : a.Reason!.Trim();
                return new DoctorDashboardScheduleItemViewModel(
                    a.Id,
                    $"{localStart.ToString("HH:mm", CultureInfo.InvariantCulture)} – {localEnd.ToString("HH:mm", CultureInfo.InvariantCulture)}",
                    a.PatientName,
                    $"{ModeLabel(a)} · {reason} · {a.Status}",
                    a.StartUtc <= now && now < a.EndUtc,
                    a.Mode == ConsultationMode.Online,
                    VideoRoomPolicy.CanDoctorJoin(a));
            })
            .ToList();

        var pendingRequests = pending
            .Select(a =>
            {
                var localStart = _clock.ToClinicTime(a.StartUtc);
                var reason = string.IsNullOrWhiteSpace(a.Reason) ? "Consultation" : a.Reason!.Trim();
                return new DoctorDashboardRequestViewModel(
                    a.Id,
                    a.PatientName,
                    a.PatientName.Initials(),
                    $"{localStart.ToString("ddd d MMM, HH:mm", CultureInfo.InvariantCulture)} · {reason} · {ModeLabel(a)}",
                    a.Mode == ConsultationMode.Online,
                    VideoRoomPolicy.CanDoctorJoin(a));
            })
            .ToList();

        var weekStart = today.AddDays(-(int)today.DayOfWeek);
        var dayCounts = new int[7];
        foreach (var appointment in appointments)
        {
            if (appointment.Status is not (AppointmentStatus.Confirmed or AppointmentStatus.Completed))
                continue;
            var day = DateOnly.FromDateTime(_clock.ToClinicTime(appointment.StartUtc));
            var offset = day.DayNumber - weekStart.DayNumber;
            if (offset is >= 0 and < 7)
                dayCounts[offset]++;
        }

        var maxDayCount = dayCounts.Max();
        var weekly = schedule.Weekly.ToDictionary(w => w.Day);
        var visitsByDay = new List<DoctorDashboardDayViewModel>();
        for (var offset = 0; offset < 7; offset++)
        {
            var date = weekStart.AddDays(offset);
            var dayHours = weekly.GetValueOrDefault(date.DayOfWeek);
            var isOff = dayHours is null || dayHours.IsOff
                        || schedule.Vacations.Any(v => date >= v.From && date <= v.To);
            var count = dayCounts[offset];
            var height = isOff && count == 0
                ? 12d
                : count == 0 || maxDayCount == 0
                    ? 0d
                    : Math.Max(8d, Math.Round(count * 74d / maxDayCount, 1));
            visitsByDay.Add(new DoctorDashboardDayViewModel(
                date.ToString("ddd", CultureInfo.InvariantCulture),
                count,
                date == today,
                isOff,
                height.ToString("0.#", CultureInfo.InvariantCulture)));
        }

        var distinctPatients = appointments.Select(a => a.PatientId).Distinct().Count();
        var avgVisitMinutes = schedule.SlotMinutes > 0 ? schedule.SlotMinutes : profile.SlotMinutes;
        var doctorName = profile.FullName;
        var surname = DoctorSurname(doctorName);

        return View(new DoctorDashboardViewModel(
            profile,
            Greeting(clinicNow.Hour),
            surname,
            clinicNow.ToString("dddd, d MMMM", CultureInfo.InvariantCulture),
            today.ToString("ddd d MMM", CultureInfo.InvariantCulture),
            $"{profile.Specialty} · {profile.City}",
            pending.Count,
            distinctPatients,
            avgVisitMinutes,
            dayCounts.Sum(),
            upNext,
            todaySchedule,
            pendingRequests,
            visitsByDay,
            payments));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> ConfirmAppointment(int id, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorIdAsync(ct);
        if (doctorId is null)
            return Forbid();

        var appointment = await LoadOwnedAppointmentAsync(doctorId.Value, id, ct);
        if (appointment is null)
            return NotFound();

        var result = await _appointments.ConfirmAsync(id, doctorId.Value, ct);
        if (result.Success)
            TempData.Success($"Appointment with {appointment.PatientName} confirmed.");
        else
            TempData.Error(result);

        return RedirectToAction(nameof(Doctor));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> RejectAppointment(int id, string? reason, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorIdAsync(ct);
        if (doctorId is null)
            return Forbid();

        var appointment = await LoadOwnedAppointmentAsync(doctorId.Value, id, ct);
        if (appointment is null)
            return NotFound();

        var result = await _appointments.RejectAsync(
            id,
            doctorId.Value,
            string.IsNullOrWhiteSpace(reason) ? "Doctor unavailable at this time" : reason.Trim(),
            ct);
        if (result.Success)
            TempData.Success($"Appointment with {appointment.PatientName} rejected.");
        else
            TempData.Error(result);

        return RedirectToAction(nameof(Doctor));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> StartVisit(int id, CancellationToken ct)
    {
        var doctorId = await GetCurrentDoctorIdAsync(ct);
        if (doctorId is null)
            return Forbid();

        var appointment = await LoadOwnedAppointmentAsync(doctorId.Value, id, ct);
        if (appointment is null)
            return NotFound();

        if (appointment.Status == AppointmentStatus.Completed)
            return RedirectToPrescriptionForm(appointment.PatientId);

        if (appointment.Status != AppointmentStatus.Confirmed)
        {
            TempData.Error(appointment.Status == AppointmentStatus.Pending
                ? "Confirm the appointment request before starting the visit."
                : "Only confirmed appointments can be started.");
            return RedirectToAction(nameof(Doctor));
        }

        var result = await _appointments.CompleteAsync(id, ct);
        if (!result.Success)
        {
            TempData.Error(result);
            return RedirectToAction(nameof(Doctor));
        }

        TempData.Success($"Visit started with {appointment.PatientName}. Write the prescription.");
        return RedirectToPrescriptionForm(appointment.PatientId);
    }

    private IActionResult RedirectToPrescriptionForm(int patientId) =>
        RedirectToAction("Create", "DoctorPrescriptions", new { patientId });

    private async Task<int?> GetCurrentDoctorIdAsync(CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (string.IsNullOrWhiteSpace(userId))
            return null;

        var profile = await _doctorProfiles.GetByUserIdAsync(userId, ct);
        return profile.Success && profile.Data is not null ? profile.Data.Id : null;
    }

    private async Task<AppointmentDto?> LoadOwnedAppointmentAsync(int doctorId, int appointmentId, CancellationToken ct)
    {
        var result = await _appointments.GetByIdAsync(appointmentId, ct);
        return result.Success && result.Data is not null && result.Data.DoctorId == doctorId
            ? result.Data
            : null;
    }

    private async Task<string> BuildLastVisitLabelAsync(int doctorId, int patientId, DateTime now, CancellationToken ct)
    {
        var result = await _appointments.GetForDoctorAsync(doctorId, ct: ct);
        var lastVisit = result
            .Where(a => a.PatientId == patientId && a.Status == AppointmentStatus.Completed && a.StartUtc < now)
            .OrderByDescending(a => a.StartUtc)
            .FirstOrDefault();
        if (lastVisit is null)
            return "No previous visit";

        string? diagnosis = null;
        var records = await _medicalRecords.GetForDoctorAsync(doctorId, patientId, ct);
        if (records.Success && records.Data is not null)
        {
            var record = records.Data
                .Where(r => r.AppointmentId == lastVisit.Id)
                .OrderByDescending(r => r.CreatedAtUtc)
                .FirstOrDefault();
            diagnosis = record?.Diagnosis;
        }

        var detail = !string.IsNullOrWhiteSpace(diagnosis)
            ? diagnosis!.Trim()
            : !string.IsNullOrWhiteSpace(lastVisit.Reason)
                ? lastVisit.Reason!.Trim()
                : "Completed visit";
        var date = _clock.ToClinicTime(lastVisit.StartUtc).ToString("d MMM yyyy", CultureInfo.InvariantCulture);
        return $"Last visit: {date} · {detail}";
    }

    private static string Greeting(int hour) => hour switch
    {
        < 12 => "Good morning",
        < 17 => "Good afternoon",
        _ => "Good evening"
    };

    private static string DoctorSurname(string fullName)
    {
        var words = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(w => !w.Trim('.').Equals("dr", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        return words.Length == 0 ? fullName : words[^1];
    }

    private static string RelativeDay(DateTime localStart, DateTime clinicNow)
    {
        if (localStart.Date == clinicNow.Date)
            return "Today";
        if (localStart.Date == clinicNow.Date.AddDays(1))
            return "Tomorrow";
        return localStart.ToString("ddd d MMM", CultureInfo.InvariantCulture);
    }

    private static int Age(DateOnly dateOfBirth, DateOnly today)
    {
        var age = today.Year - dateOfBirth.Year;
        if (dateOfBirth > today.AddYears(-age))
            age--;
        return age;
    }

    private static string ModeLabel(AppointmentDto appointment) =>
        appointment.Mode == ConsultationMode.Online ? "Online video" : "In-clinic";

    private static string TypeLabel(AppointmentType type) => type switch
    {
        AppointmentType.FollowUp => "Follow-up",
        AppointmentType.Emergency => "Emergency",
        _ => "New visit"
    };

    [HttpGet]
    [Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> EditDoctorProfile(CancellationToken ct)
    {
        var userId = User.GetUserId();

        if (string.IsNullOrWhiteSpace(userId))
            return RedirectToAction("Login", "Account");

        var result = await _doctorProfiles.GetByUserIdAsync(userId, ct);

        if (!result.Success || result.Data is null)
            return NotFound();

        var model = new EditDoctorProfileViewModel
        {
            City = result.Data.City,
            Hospital = result.Data.Hospital,
            Bio = result.Data.Bio,
            Fee = result.Data.Fee,
            YearsExperience = result.Data.YearsExperience,
            CurrentImageUrl = result.Data.ImageUrl
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> EditDoctorProfile(
        EditDoctorProfileViewModel model,
        CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return View(model);

        var userId = User.GetUserId();

        if (string.IsNullOrWhiteSpace(userId))
            return RedirectToAction("Login", "Account");

        var profile = await _doctorProfiles.GetByUserIdAsync(userId, ct);

        if (!profile.Success || profile.Data is null)
            return NotFound();

        string? uploadedUrl = null;
        if (model.ProfileImage is { Length: > 0 })
        {
            var upload = await _imageStorage.SaveImageAsync(model.ProfileImage, "doctors", ct);
            if (!upload.Success)
            {
                ModelState.AddModelError(nameof(model.ProfileImage), upload.Error ?? "Could not upload image.");
                model.CurrentImageUrl = profile.Data.ImageUrl;
                return View(model);
            }
            uploadedUrl = upload.Url;
        }

        var request = new UpdateDoctorProfileRequest(
            model.City,
            model.Hospital,
            model.Bio,
            model.Fee,
            model.YearsExperience,
            uploadedUrl);

        var result = await _doctorProfiles.UpdateAsync(
            profile.Data.Id, request, ct);

        if (!result.Success)
        {
            _imageStorage.DeleteIfLocalUpload(uploadedUrl);   // the new file is not referenced by anything
            ModelState.AddModelError(
                string.Empty,
                result.Message ?? "Could not update your profile.");
            model.CurrentImageUrl = profile.Data.ImageUrl;
            return View(model);
        }

        if (uploadedUrl is not null)
            _imageStorage.DeleteIfLocalUpload(profile.Data.ImageUrl);   // old photo goes only after the save worked

        TempData.Success("Your profile was updated successfully.");

        return RedirectToAction(nameof(Doctor));
    }
}