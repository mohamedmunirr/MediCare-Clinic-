using System.Diagnostics;
using MediCare.Web.Infrastructure;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Owner: Ashraf. Target of UseExceptionHandler("/Error") and UseStatusCodePagesWithReExecute("/Error/{0}").
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[Route("Error")]
public class ErrorController : Controller
{
    [Route("")]
    public IActionResult Index()
    {
        // Same id the GlobalExceptionHandler logged, so a user can quote it and we can find the log line.
        var traceId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        Response.StatusCode = StatusCodes.Status500InternalServerError;
        return View("~/Views/Home/Error.cshtml",
            new ErrorViewModel(500, "Something went wrong", "Please try again. If it keeps happening, tell the clinic and quote the reference below.", traceId));
    }

    [Route("{statusCode:int}")]
    public IActionResult Status(int statusCode)
    {
        var feature = HttpContext.Features.Get<IStatusCodeReExecuteFeature>();
        var traceId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        var vm = statusCode switch
        {
            404 => new ErrorViewModel(404, "Page not found", "The page you asked for does not exist or was moved.", traceId),
            403 => new ErrorViewModel(403, "Access denied", ErrorMessages.For(Services.Contracts.Common.ErrorCodes.NotAllowed), traceId),
            _ => new ErrorViewModel(statusCode, "Something went wrong", ErrorMessages.Fallback, traceId)
        };
        Response.StatusCode = statusCode;
        ViewData["OriginalPath"] = feature?.OriginalPath;
        return View("~/Views/Home/Error.cshtml", vm);
    }
}
