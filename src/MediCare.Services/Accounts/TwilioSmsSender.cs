using System.Net.Http.Headers;
using System.Text;
using MediCare.Data;
using MediCare.Services.Contracts.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MediCare.Services.Accounts;

/// <summary>Twilio REST adapter. When credentials are absent, registration falls back to LogSmsSender.</summary>
public sealed class TwilioSmsSender : ISmsSender
{
    private readonly HttpClient _http;
    private readonly ApplicationDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly ILogger<TwilioSmsSender> _log;

    public TwilioSmsSender(HttpClient http, ApplicationDbContext db, IConfiguration configuration, ILogger<TwilioSmsSender> log)
    {
        _http = http;
        _db = db;
        _configuration = configuration;
        _log = log;
    }

    public async Task SendAsync(string userId, string message, CancellationToken ct = default)
    {
        var accountSid = _configuration["Notifications:Twilio:AccountSid"];
        var authToken = _configuration["Notifications:Twilio:AuthToken"];
        var fromNumber = _configuration["Notifications:Twilio:FromNumber"];
        if (string.IsNullOrWhiteSpace(accountSid) || string.IsNullOrWhiteSpace(authToken) || string.IsNullOrWhiteSpace(fromNumber))
        {
            _log.LogInformation("Twilio is not configured. SMS for {UserId} was not sent.", userId);
            return;
        }

        var toNumber = await _db.Users.AsNoTracking().Where(x => x.Id == userId)
            .Select(x => x.PhoneNumber).SingleOrDefaultAsync(ct);
        if (!PhoneNumberNormalizer.TryNormalize(toNumber, out var normalizedTo))
        {
            _log.LogWarning("Cannot send Twilio SMS: user {UserId} has no valid international phone number.", userId);
            return;
        }
        if (!PhoneNumberNormalizer.TryNormalize(fromNumber, out var normalizedFrom))
        {
            _log.LogError("Twilio FromNumber is not in E.164 format. Check User Secrets.");
            return;
        }

        var url = $"https://api.twilio.com/2010-04-01/Accounts/{Uri.EscapeDataString(accountSid)}/Messages.json";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["To"] = normalizedTo,
                ["From"] = normalizedFrom,
                ["Body"] = message
            })
        };
        var credentials = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{accountSid}:{authToken}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);

        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var details = await response.Content.ReadAsStringAsync(ct);
            _log.LogError("Twilio returned {StatusCode} for user {UserId}: {Response}", (int)response.StatusCode, userId,
                details.Length > 500 ? details[..500] : details);
            response.EnsureSuccessStatusCode();
        }
        _log.LogInformation("Twilio accepted an SMS for user {UserId}.", userId);
    }
}
