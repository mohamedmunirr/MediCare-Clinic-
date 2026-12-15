using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MediCare.Data;
using MediCare.Data.Entities;
using MediCare.Services.Accounts;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediCare.Tests.Accounts;

public class NotificationSenderAdapterTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private ApplicationDbContext _db = null!;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync();
        _db.Users.Add(new ApplicationUser
        {
            Id = "sender-user", UserName = "sender@example.test", NormalizedUserName = "SENDER@EXAMPLE.TEST",
            Email = "sender@example.test", NormalizedEmail = "SENDER@EXAMPLE.TEST", PhoneNumber = "+201001234567",
            FullName = "Sender Test", SecurityStamp = Guid.NewGuid().ToString()
        });
        await _db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task SendGrid_adapter_posts_to_api_with_bearer_auth_and_user_email()
    {
        var handler = new CaptureHandler();
        var client = new HttpClient(handler);
        var config = Configuration(new Dictionary<string, string?>
        {
            ["Notifications:SendGrid:ApiKey"] = "test-sendgrid-key",
            ["Notifications:SendGrid:FromEmail"] = "noreply@example.test"
        });
        var sender = new SendGridEmailSender(client, _db, config, NullLogger<SendGridEmailSender>.Instance);

        await sender.SendAsync("sender-user", "Subject", "Message");

        Assert.Equal("https://api.sendgrid.com/v3/mail/send", handler.RequestUri!.ToString());
        Assert.Equal("Bearer", handler.Authorization!.Scheme);
        Assert.Equal("test-sendgrid-key", handler.Authorization.Parameter);
        Assert.Contains("sender@example.test", handler.Body);
        Assert.Contains("noreply@example.test", handler.Body);
    }

    [Fact]
    public async Task Twilio_adapter_posts_form_encoded_e164_numbers_with_basic_auth()
    {
        var handler = new CaptureHandler();
        var client = new HttpClient(handler);
        var config = Configuration(new Dictionary<string, string?>
        {
            ["Notifications:Twilio:AccountSid"] = "AC123456789",
            ["Notifications:Twilio:AuthToken"] = "test-token",
            ["Notifications:Twilio:FromNumber"] = "+201099999999"
        });
        var sender = new TwilioSmsSender(client, _db, config, NullLogger<TwilioSmsSender>.Instance);

        await sender.SendAsync("sender-user", "Test SMS");

        Assert.Contains("AC123456789/Messages.json", handler.RequestUri!.ToString());
        Assert.Equal("Basic", handler.Authorization!.Scheme);
        Assert.Contains("To=%2B201001234567", handler.Body);
        Assert.Contains("From=%2B201099999999", handler.Body);
        Assert.Contains("Body=Test+SMS", handler.Body);
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }
        public AuthenticationHeaderValue? Authorization { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            Authorization = request.Headers.Authorization;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.Accepted) { Content = new StringContent(string.Empty, Encoding.UTF8) };
        }
    }
}
