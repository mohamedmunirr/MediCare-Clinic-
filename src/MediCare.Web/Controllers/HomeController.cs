using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Booking;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Find a doctor. Thin controller: the filter comes from the query string (so a search link can be shared),
// the services do the work, and the view shows the empty and error states.
[AllowAnonymous]
public class HomeController : Controller
{
    private readonly IDoctorDiscoveryService _discovery;
    private readonly ISpecializationService _specs;
    private readonly IClinicSettingsService _settings;
    private readonly ILogger<HomeController> _log;

    public HomeController(
        IDoctorDiscoveryService discovery,
        ISpecializationService specs,
        IClinicSettingsService settings,
        ILogger<HomeController> log)
    {
        _discovery = discovery;
        _specs = specs;
        _settings = settings;
        _log = log;
    }

    public async Task<IActionResult> Index(DoctorFilter filter, CancellationToken ct)
    {
        var doctors = new PagedResult<DoctorCardDto>(Array.Empty<DoctorCardDto>(), 0, Math.Max(1, filter.Page), filter.PageSize > 0 ? filter.PageSize : 12);
        IReadOnlyList<SpecializationDto> specializations = Array.Empty<SpecializationDto>();
        string? error = null;

        try
        {
            try
            {
                var clinicSettings = await _settings.GetAsync(ct);
                ViewBag.HeroImageUrl = clinicSettings.HeroImageUrl;
                ViewBag.SecondaryImageUrl = clinicSettings.SecondaryImageUrl;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogWarning(ex, "Home page banner images could not be loaded; showing the default hero");
            }

            specializations = await _specs.ListAsync(ct);
            var result = await _discovery.SearchAsync(filter, ct);
            if (result.Success && result.Data is not null) doctors = result.Data;
            else error = ErrorMessages.For(result);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // the visitor left the page
        }
        catch (Exception ex)
        {
            // The landing page must stay usable when a dependency fails: log it, then show the error state with a retry link.
            _log.LogError(ex, "Doctor search failed");
            error = ErrorMessages.Fallback;
        }

        return View(new DoctorListViewModel(filter, doctors, specializations, error));
    }

    public IActionResult AccessDenied() => View();

    public IActionResult Error() => View();
}