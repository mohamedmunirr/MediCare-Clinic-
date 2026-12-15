using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Owner: Natalie. Patient prescription history and HTML print view (Day 6).
// Ownership/access checks for GetPrintDataAsync belong inside IPrescriptionService, not in this controller.
[Authorize(Roles = Roles.Patient)]
public class PrescriptionsController : Controller
{
    private readonly IPatientService _patients;
    private readonly IPrescriptionService _prescriptions;
    private readonly ILogger<PrescriptionsController> _log;

    public PrescriptionsController(
        IPatientService patients,
        IPrescriptionService prescriptions,
        ILogger<PrescriptionsController> log)
    {
        _patients = patients;
        _prescriptions = prescriptions;
        _log = log;
    }

    [HttpGet("/Prescriptions")]
    public async Task<IActionResult> Index(CancellationToken ct = default)
    {
        try
        {
            var profile = User.GetPatientId() is int patientId
                ? await _patients.GetProfileAsync(patientId, ct)
                : await _patients.GetByUserIdAsync(User.GetUserId() ?? "", ct);

            if (!profile.Success || profile.Data is null)
            {
                return View(PrescriptionHistoryViewModel.Failed(
                    profile.ErrorCode == ErrorCodes.NotFound
                        ? "Your patient profile could not be found."
                        : ErrorMessages.For(profile)));
            }

            var items = await _prescriptions.GetForPatientAsync(profile.Data.Id, ct);
            var ordered = items.OrderByDescending(p => p.IssuedAtUtc).ToList();
            return View(new PrescriptionHistoryViewModel(profile.Data.FullName, ordered));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Failed to load patient prescription history");
            return View(PrescriptionHistoryViewModel.Failed(ErrorMessages.Fallback));
        }
    }

    [HttpGet("/Prescriptions/Print/{id:int}")]
    [HttpGet("/Prescriptions/{id:int}")]
    public async Task<IActionResult> Print(int id, CancellationToken ct = default)
    {
        if (id <= 0)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return View("Print", PrescriptionPrintViewModel.Failed(
                "Prescription not found",
                "Check the prescription link or open one from My care."));
        }

        ServiceResult<PrescriptionDto> result;
        try
        {
            result = await _prescriptions.GetPrintDataAsync(id, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Failed to load prescription {PrescriptionId}", id);
            Response.StatusCode = StatusCodes.Status500InternalServerError;
            return View("Print", PrescriptionPrintViewModel.Failed(
                "We could not load this prescription",
                ErrorMessages.Fallback));
        }

        if (!result.Success || result.Data is null)
        {
            var (statusCode, title, message) = result.ErrorCode switch
            {
                ErrorCodes.NotFound => (
                    StatusCodes.Status404NotFound,
                    "Prescription not found",
                    "This prescription could not be found or has been removed."),
                ErrorCodes.NotAllowed => (
                    StatusCodes.Status403Forbidden,
                    "Access denied",
                    ErrorMessages.For(result)),
                _ => (
                    StatusCodes.Status400BadRequest,
                    "We could not load this prescription",
                    ErrorMessages.For(result))
            };
            Response.StatusCode = statusCode;
            return View("Print", PrescriptionPrintViewModel.Failed(title, message));
        }

        var history = await TryLoadHistoryAsync(ct);
        return View("Print", new PrescriptionPrintViewModel(result.Data, history));
    }

    private async Task<IReadOnlyList<PrescriptionDto>> TryLoadHistoryAsync(CancellationToken ct)
    {
        try
        {
            var profile = User.GetPatientId() is int patientId
                ? await _patients.GetProfileAsync(patientId, ct)
                : await _patients.GetByUserIdAsync(User.GetUserId() ?? "", ct);

            if (!profile.Success || profile.Data is null)
                return Array.Empty<PrescriptionDto>();

            var items = await _prescriptions.GetForPatientAsync(profile.Data.Id, ct);
            return items.OrderByDescending(p => p.IssuedAtUtc).ToList();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Could not load prescription history sidebar for print view");
            return Array.Empty<PrescriptionDto>();
        }
    }
}
