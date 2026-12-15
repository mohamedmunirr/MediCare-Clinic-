using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Contracts.Admin;

// Owner: Natalie
public interface ISpecializationService
{
    Task<IReadOnlyList<SpecializationDto>> ListAsync(CancellationToken ct = default);
    Task<ServiceResult<int>> AddAsync(string name, CancellationToken ct = default);
    Task<ServiceResult> RemoveAsync(int id, CancellationToken ct = default);
}

public interface IClinicSettingsService
{
    Task<ClinicSettingsDto> GetAsync(CancellationToken ct = default);
    Task<ServiceResult> SaveAsync(ClinicSettingsDto settings, CancellationToken ct = default);
}

public interface IAdminService { Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken ct = default); }

// Reports read the database directly and read-only (agreed exception).
public interface IReportService
{
    Task<IReadOnlyList<MonthlyPoint>> MonthlyAppointmentsAsync(int year, CancellationToken ct = default);
    Task<IReadOnlyList<NamedCount>> TopSpecializationsAsync(int take, CancellationToken ct = default);
    Task<IReadOnlyList<NamedCount>> TopDoctorsAsync(int take, CancellationToken ct = default);
    Task<DemographicsDto> DemographicsAsync(CancellationToken ct = default);           // gender and age bands of all patients
    Task<RevenueReportDto> RevenueAsync(int year, CancellationToken ct = default);      // paid vs pending, paid by specialization
    Task<ServiceResult<byte[]>> ExportAsync(string format, int year, CancellationToken ct = default);   // "pdf" or "xlsx"
}
