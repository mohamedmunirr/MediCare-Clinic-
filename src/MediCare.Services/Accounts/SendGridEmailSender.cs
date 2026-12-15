using System.Net.Http.Headers;
using System.Net.Http.Json;
using MediCare.Data;
using MediCare.Services.Contracts.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MediCare.Services.Accounts;

/// <summary>SendGrid adapter. When credentials are absent, registration falls back to LogEmailSender.</summary>
public sealed class SendGridEmailSender : IEmailSender
{
    private readonly HttpClient _http;
    private readonly ApplicationDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly ILogger<SendGridEmailSender> _log;

    public SendGridEmailSender(HttpClient http, ApplicationDbContext db, IConfiguration configuration, ILogger<SendGridEmailSender> log)
    {
        _http = http;
        _db = db;
        _configuration = configuration;
        _log = log;
    }

    public async Task SendAsync(string userId, string subject, string body, CancellationToken ct = default)
    {
        var apiKey = _configuration["Notifications:SendGrid:ApiKey"];
        var fromEmail = _configuration["Notifications:SendGrid:FromEmail"];
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(fromEmail))
        {
            _log.LogInformation("SendGrid is not configured. Email for {UserId} was not sent.", userId);
            return;
        }

        var toEmail = await _db.Users.AsNoTracking().Where(x => x.Id == userId)
            .Select(x => x.Email).SingleOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(toEmail))
        {
            _log.LogWarning("Cannot send SendGrid email: user {UserId} has no email address.", userId);
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.sendgrid.com/v3/mail/send");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = JsonContent.Create(new
        {
            personalizations = new[] { new { to = new[] { new { email = toEmail } } } },
            from = new { email = fromEmail, name = "MediCare" },
            subject,
            content = new[] { new { type = "text/plain", value = body } }
        });

        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var details = await response.Content.ReadAsStringAsync(ct);
            _log.LogError("SendGrid returned {StatusCode} for user {UserId}: {Response}", (int)response.StatusCode, userId,
                details.Length > 500 ? details[..500] : details);
            response.EnsureSuccessStatusCode();
        }
        _log.LogInformation("SendGrid accepted an email for user {UserId}.", userId);
    }
}
