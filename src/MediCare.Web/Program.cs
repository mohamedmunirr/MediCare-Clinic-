using MediCare.Data;
using MediCare.Data.Entities;
using MediCare.Data.Repositories;
using MediCare.Data.Seed;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Registration;
using MediCare.Web.Hubs;
using MediCare.Web.Infrastructure;
using MediCare.Web.Realtime;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// Logging: Serilog, configured from the "Serilog" section of appsettings (console + daily rolling file under logs/).
builder.Host.UseSerilog((ctx, services, lc) => lc
    .ReadFrom.Configuration(ctx.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

// Data layer.
builder.Services.AddDbContext<ApplicationDbContext>(o => o.UseSqlServer(config.GetConnectionString("Default")));
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

// Features: each owner edits only their own AddXxxFeature method (MediCare.Services/Registration).
builder.Services
    .AddFakeStore()
    .AddSharedServices()            // Mohamed (IClinicClock)
    .AddBookingFeature(config)      // Mohamed + Natalie
    .AddDoctorsFeature(config)      // Leqaa
    .AddAccountsFeature(config)     // Malak
    .AddAdminFeature(config)        // Natalie
    .AddAdminManagement();          // Ashraf: admin doctors/patients/appointments screens

builder.Services.AddScoped<IImageStorage, LocalImageStorage>();

builder.Services.AddControllersWithViews();

// Real-time notifications. The SignalR notifier replaces the log-only one registered by AddAccountsFeature.
builder.Services.AddSignalR();
builder.Services.AddSingleton<VideoRoomRegistry>();
builder.Services.AddScoped<IRealtimeNotifier, SignalRRealtimeNotifier>();
builder.Services.AddHealthChecks();

// ASP.NET Core Identity (Malak / Natalie).
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.User.RequireUniqueEmail = true;
    options.SignIn.RequireConfirmedEmail = false;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
    options.Lockout.AllowedForNewUsers = true;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Home/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.SlidingExpiration = true;
});
builder.Services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, MediCareClaimsPrincipalFactory>();
builder.Services.AddAuthorization();

// Errors: one handler logs with the trace id, then /Error renders the friendly page.
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

var app = builder.Build();

if (!app.Environment.IsDevelopment() || config.GetValue<bool>("Errors:FriendlyInDevelopment"))
    app.UseExceptionHandler("/Error");
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseStatusCodePagesWithReExecute("/Error/{0}");

app.UseHttpsRedirection();
app.UseStaticFiles();

var uploadsRoot = LocalImageStorage.ResolveRoot(builder.Environment, config);
Directory.CreateDirectory(uploadsRoot);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadsRoot),
    RequestPath = "/uploads"
});

app.UseSerilogRequestLogging();
app.UseRouting();
app.UseAuthentication();

//if (app.Environment.IsDevelopment()) app.UseMiddleware<DevRoleMiddleware>();
app.UseAuthorization();

app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapHub<NotificationHub>("/hubs/notifications");
app.MapHub<VideoHub>("/hubs/video");
app.MapHealthChecks("/health");

if (config.GetValue<bool>("Database:MigrateOnStart"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.MigrateAsync();
    await DbSeeder.SeedAsync(db, config.GetValue<bool>("Database:SeedDemoData"));
}

app.Run();

public partial class Program { }