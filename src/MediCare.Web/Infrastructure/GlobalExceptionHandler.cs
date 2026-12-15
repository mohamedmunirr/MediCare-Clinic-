using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;

namespace MediCare.Web.Infrastructure;

// Owner: Ashraf. Logs every unhandled exception once, with the trace id the Error page shows, then lets
// UseExceptionHandler("/Error") re-execute the request to render the friendly page.
public class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _log;
    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> log) => _log = log;

    public ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        var traceId = Activity.Current?.Id ?? ctx.TraceIdentifier;
        _log.LogError(ex, "Unhandled exception {ExceptionType} on {Method} {Path}. TraceId {TraceId}",
            ex.GetType().Name, ctx.Request.Method, ctx.Request.Path.Value, traceId);
        return ValueTask.FromResult(false);   // false: fall through to the /Error page
    }
}
