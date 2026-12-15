using MediCare.Data.Enums;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

[Authorize]
public class DashboardController : Controller
{
    private readonly IPatientService _patients;
    private readonly INotificationService _notifications;
    private readonly IDoctorProfileService _doctorProfiles;
    private readonly IWorkingHoursService _workingHours;
    private readonly IAppointmentService _appointments;
    private readonly IAdminService _admin;
    private readonly FakeStore _fakeStore;
    private readonly IImageStorage _imageStorage;

    public DashboardController(
        IPatientService patients,
        INotificationService notifications,
        IDoctorProfileService doctorProfiles,
        IWorkingHoursService workingHours,
        IAppointmentService appointments,
        IAdminService admin,
        FakeStore fakeStore,
        IImageStorage imageStorage)
    {
        _patients = patients;
        _notifications = notifications;
        _doctorProfiles = doctorProfiles;
        _workingHours = workingHours;
        _appointments = appointments;
        _admin = admin;
        _fakeStore = fakeStore;
        _imageStorage = imageStorage;
    }

    public IActionResult Index()
    {
        if (User.IsInRole(Roles.Patient))
            return RedirectToAction(nameof(Patient));

        if (User.IsInRole(Roles.Doctor))
            return RedirectToAction(nameof(Doctor));

        if (User.IsInRole(Roles.Admin))
            return RedirectToAction(nameof(Admin));

        return RedirectToAction("Login", "Account");
    }

    [Authorize(Roles = Roles.Patient)]
    public async Task<IActionResult> Patient(CancellationToken ct)
    {
        var profile = User.GetPatientId() is int patientId
            ? await _patients.GetProfileAsync(patientId, ct)
            : await _patients.GetByUserIdAsync(User.GetUserId() ?? "", ct);

        if (!profile.Success || profile.Data is null)
            return NotFound("Patient profile was not found.");

        var appointments = await _appointments.GetForPatientAsync(
            profile.Data.Id, ct: ct);

        var unread = await _notifications.UnreadCountAsync(
            profile.Data.UserId, ct);

        return View(new PatientDashboardViewModel(
            profile.Data, appointments, unread));
    }

    [Authorize(Roles = Roles.Doctor)]
    public async Task<IActionResult> Doctor(CancellationToken ct)
    {
        var userId = User.GetUserId();

        if (string.IsNullOrWhiteSpace(userId))
            return RedirectToAction("Login", "Account");

        var profile = await _doctorProfiles.GetByUserIdAsync(userId, ct);

        if (!profile.Success || profile.Data is null)
            return NotFound("Doctor profile was not found.");

        var account = _fakeStore.Accounts
            .FirstOrDefault(a => a.UserId == userId);

        var appointments = await _appointments.GetForDoctorAsync(
            profile.Data.Id, ct: ct);

        var schedule = await _workingHours.GetScheduleAsync(
            profile.Data.Id, ct);

        return View(new DoctorDashboardViewModel(
            profile.Data,
            account?.Email,
            account?.Phone,
            account?.LicenseNumber,
            appointments,
            schedule));
    }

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

        TempData["DashboardMessage"] =
            "Your profile was updated successfully.";

        return RedirectToAction(nameof(Doctor));
    }

    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Admin(CancellationToken ct)
    {
        var summary = await _admin.GetSummaryAsync(ct);

        var pending = await _doctorProfiles.ListForAdminAsync(
            DoctorStatus.Pending, ct: ct);

        var others = await _doctorProfiles.ListForAdminAsync(
            null, ct: ct);

        var patients = await _patients.SearchAsync(
            null, null, 1, 20, ct);

        AdminDoctorRowViewModel ToRow(DoctorProfileDto doctor)
        {
            var account = _fakeStore.Accounts
                .FirstOrDefault(a => a.DoctorId == doctor.Id);

            return new AdminDoctorRowViewModel(
                doctor,
                account?.Email,
                account?.Phone,
                account?.LicenseNumber);
        }

        return View(new AdminDashboardViewModel(
            summary,
            pending.Select(ToRow).ToList(),
            others.Where(d => d.Status != DoctorStatus.Pending)
                .Select(ToRow).ToList(),
            patients.Items));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> ApproveDoctor(
        int id,
        CancellationToken ct)
    {
        var result = await _doctorProfiles.SetStatusAsync(
            id, DoctorStatus.Approved, ct);

        if (!result.Success)
        {
            TempData["DashboardMessage"] =
                result.Message ?? "Could not approve the doctor.";
        }
        else
        {
            TempData["DashboardMessage"] =
                "Doctor approved. They can now sign in to the Doctor Dashboard.";
        }

        return RedirectToAction(nameof(Admin));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> RejectDoctor(
        int id,
        CancellationToken ct)
    {
        var result = await _doctorProfiles.SetStatusAsync(
            id, DoctorStatus.Rejected, ct);

        TempData["DashboardMessage"] = result.Success
            ? "Doctor registration rejected."
            : result.Message ?? "Could not reject your doctor.";

        return RedirectToAction(nameof(Admin));
    }
}