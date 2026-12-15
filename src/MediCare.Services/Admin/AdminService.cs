using MediCare.Data;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Dtos;
using Microsoft.EntityFrameworkCore;

namespace MediCare.Services.Admin;

// Owner: Ashraf (admin side). Real IAdminService: dashboard numbers. Revenue = all Paid payments, matching the Fake.
public class AdminService : IAdminService
{
    private readonly ApplicationDbContext _db;
    public AdminService(ApplicationDbContext db) => _db = db;

    public async Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken ct = default)
    {
        var paid = await _db.Payments.AsNoTracking().Where(p => p.Status == PaymentStatus.Paid && p.Type == PaymentType.ConsultationFee)
            .Select(p => p.Amount).ToListAsync(ct);
        return new DashboardSummaryDto(
            await _db.Appointments.CountAsync(ct),
            await _db.DoctorProfiles.CountAsync(d => d.Status == DoctorStatus.Approved, ct),
            await _db.PatientProfiles.CountAsync(ct),
            paid.Sum(),
            await _db.DoctorProfiles.CountAsync(d => d.Status == DoctorStatus.Pending, ct));
    }
}
