using MediCare.Data.Entities;
using MediCare.Data.Repositories;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using Microsoft.EntityFrameworkCore;

namespace MediCare.Services.Admin;

// Owner: Ashraf (admin side). One ClinicSettings row (seeded by DbSeeder); created here if it is missing.
public class ClinicSettingsService : IClinicSettingsService
{
    private readonly IUnitOfWork _uow;
    public ClinicSettingsService(IUnitOfWork uow) => _uow = uow;

    public async Task<ClinicSettingsDto> GetAsync(CancellationToken ct = default) =>
        ToDto(await _uow.Repository<ClinicSettings>().Query().OrderBy(s => s.Id).FirstOrDefaultAsync(ct) ?? new ClinicSettings());

    public async Task<ServiceResult> SaveAsync(ClinicSettingsDto dto, CancellationToken ct = default)
    {
        if (AdminRules.ValidateSettings(dto) is { } bad) return bad;
        var repo = _uow.Repository<ClinicSettings>();
        var row = await repo.Query(tracking: true).OrderBy(s => s.Id).FirstOrDefaultAsync(ct);
        if (row is null) { row = new ClinicSettings(); await repo.AddAsync(row, ct); }

        row.ClinicName = dto.ClinicName.Trim();
        row.DefaultSlotMinutes = dto.DefaultSlotMinutes;
        row.ReminderHours = dto.ReminderHours;
        row.SmsEnabled = dto.SmsEnabled;
        row.EmailEnabled = dto.EmailEnabled;
        row.ApproveDoctorsManually = dto.ApproveDoctorsManually;
        row.AllowDarkMode = dto.AllowDarkMode;
        row.HeroImagePath = dto.HeroImageUrl;
        row.SecondaryImagePath = dto.SecondaryImageUrl;

        await _uow.CompleteAsync(ct);
        return ServiceResult.Ok();
    }

    private static ClinicSettingsDto ToDto(ClinicSettings s) =>
        new(s.ClinicName, s.DefaultSlotMinutes, s.ReminderHours, s.SmsEnabled, s.EmailEnabled,
            s.ApproveDoctorsManually, s.AllowDarkMode, s.HeroImagePath, s.SecondaryImagePath);
}