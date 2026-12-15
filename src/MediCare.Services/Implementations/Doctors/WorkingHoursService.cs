using Microsoft.EntityFrameworkCore;
using MediCare.Data.Entities;
using MediCare.Data.Repositories;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;

namespace MediCare.Services.Implementations.Doctors;

public class WorkingHoursService : IWorkingHoursService
{
    private readonly IUnitOfWork _unitOfWork;

    public WorkingHoursService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    public async Task<ScheduleDto> GetScheduleAsync(
        int doctorId,
        CancellationToken ct = default)
    {
        var doctor = await _unitOfWork.Doctors.GetByIdAsync(doctorId, ct);

        if (doctor is null)
        {
            return new ScheduleDto(
                doctorId,
                30,
                Array.Empty<DayHoursDto>(),
                Array.Empty<VacationDto>());
        }

        var hours = await _unitOfWork.Repository<WorkingHours>()
            .Query()
            .Where(x => x.DoctorId == doctorId)
            .ToListAsync(ct);

        var vacations = await _unitOfWork.Repository<DoctorVacation>()
            .Query()
            .Where(x => x.DoctorId == doctorId)
            .OrderBy(x => x.FromDate)
            .ToListAsync(ct);

        var weekly = Enum.GetValues<DayOfWeek>()
            .Select(day =>
            {
                var item = hours.FirstOrDefault(x => x.Day == day);

                return item is null
                    ? new DayHoursDto(day, TimeSpan.Zero, TimeSpan.Zero, true)
                    : new DayHoursDto(
                        day,
                        item.StartTime,
                        item.EndTime,
                        item.IsOff);
            })
            .ToList();

        var vacationDtos = vacations
            .Select(x => new VacationDto(
                x.Id,
                x.FromDate,
                x.ToDate))
            .ToList();

        return new ScheduleDto(
            doctorId,
            doctor.SlotMinutes,
            weekly,
            vacationDtos);
    }

    public async Task<ServiceResult> SaveWeeklyAsync(
        int doctorId,
        int slotMinutes,
        IReadOnlyList<DayHoursDto> weekly,
        CancellationToken ct = default)
    {
        if (slotMinutes <= 0 || weekly is null)
            return ServiceResult.Fail(ErrorCodes.Invalid);

        if (weekly.Count != 7 ||
    weekly.GroupBy(x => x.Day).Any(g => g.Count() > 1) ||
    weekly.Any(x => x is null))
        {
            return ServiceResult.Fail(ErrorCodes.Invalid);
        }

        foreach (var day in weekly)
        {
            if (!Enum.IsDefined(day.Day))
                return ServiceResult.Fail(ErrorCodes.Invalid);

            if (!day.IsOff &&
                (day.From < TimeSpan.Zero ||
                 day.To > TimeSpan.FromDays(1) ||
                 day.From >= day.To))
            {
                return ServiceResult.Fail(ErrorCodes.Invalid);
            }
        }

        var doctor = await _unitOfWork.Doctors.GetByIdAsync(doctorId, ct);

        if (doctor is null)
            return ServiceResult.Fail(ErrorCodes.NotFound);

        var repository = _unitOfWork.Repository<WorkingHours>();

        var existing = await repository.Query(tracking: true)
            .Where(x => x.DoctorId == doctorId)
            .ToListAsync(ct);

        foreach (var item in existing)
            repository.Remove(item);

        foreach (var day in weekly)
        {
            await repository.AddAsync(new WorkingHours
            {
                DoctorId = doctorId,
                Day = day.Day,
                StartTime = day.From,
                EndTime = day.To,
                IsOff = day.IsOff
            }, ct);
        }

        doctor.SlotMinutes = slotMinutes;

        await _unitOfWork.CompleteAsync(ct);

        return ServiceResult.Ok();
    }

    public async Task<ServiceResult<int>> AddVacationAsync(
        int doctorId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default)
    {
        if (from > to)
            return ServiceResult<int>.Fail(ErrorCodes.Invalid);

        var doctor = await _unitOfWork.Doctors.GetByIdAsync(doctorId, ct);

        if (doctor is null)
            return ServiceResult<int>.Fail(ErrorCodes.NotFound);

        var vacation = new DoctorVacation
        {
            DoctorId = doctorId,
            FromDate = from,
            ToDate = to
        };

        await _unitOfWork.Repository<DoctorVacation>()
            .AddAsync(vacation, ct);

        await _unitOfWork.CompleteAsync(ct);

        return ServiceResult<int>.Ok(vacation.Id);
    }

    public async Task<ServiceResult> RemoveVacationAsync(
        int doctorId,
        int vacationId,
        CancellationToken ct = default)
    {
        var vacation = await _unitOfWork.Repository<DoctorVacation>()
            .Query(tracking: true)
            .FirstOrDefaultAsync(
                x => x.Id == vacationId && x.DoctorId == doctorId,
                ct);

        if (vacation is null)
            return ServiceResult.Fail(ErrorCodes.NotFound);

        _unitOfWork.Repository<DoctorVacation>().Remove(vacation);

        await _unitOfWork.CompleteAsync(ct);

        return ServiceResult.Ok();
    }
}