using MediCare.Data.Entities;
using MediCare.Data.Enums;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Discovery;
using MediCare.Services.Infrastructure;
using MediCare.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediCare.Tests.Discovery;

// Runs the real service against in-memory SQLite, with availability scripted by StubAvailabilityService.
public class DoctorDiscoveryServiceTests : IDisposable
{
    // 23:30 UTC on 1 Dec is 01:30 on 2 Dec in Cairo, so "today" for the clinic is 2 Dec while the UTC date is still 1 Dec.
    private static readonly DateTime Now = new(2026, 12, 1, 23, 30, 0, DateTimeKind.Utc);
    private static readonly DateOnly ClinicToday = new(2026, 12, 2);

    private readonly TestDb _db = new();
    private readonly StubAvailabilityService _availability = new();
    private readonly Specialization _cardiology = new() { Name = "Cardiology" };
    private readonly Specialization _dermatology = new() { Name = "Dermatology" };
    private int _next;

    public DoctorDiscoveryServiceTests()
    {
        _db.Db.Specializations.AddRange(_cardiology, _dermatology);
        _db.Db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private DoctorDiscoveryService Service() => new(_db.Uow, _availability,
        new ClinicClock(new FixedTimeProvider(Now), ClinicClock.FindClinicZone()), NullLogger<DoctorDiscoveryService>.Instance);

    private DoctorProfile AddDoctor(string fullName, string city = "Cairo", Specialization? specialization = null,
        DoctorStatus status = DoctorStatus.Approved, decimal fee = 300m)
    {
        var user = new ApplicationUser { Id = "user-" + ++_next, UserName = "user" + _next, FullName = fullName };
        var doctor = new DoctorProfile { UserId = user.Id, User = user, City = city, ConsultationFee = fee, Status = status };
        doctor.DoctorSpecializations.Add(new DoctorSpecialization { Specialization = specialization ?? _cardiology, IsPrimary = true });
        _db.Db.DoctorProfiles.Add(doctor);
        _db.Db.SaveChanges();
        return doctor;
    }

    private static DateTime At(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, DateTimeKind.Utc);

    private async Task<PagedResult<DoctorCardDto>> SearchAsync(DoctorFilter filter)
    {
        var result = await Service().SearchAsync(filter);
        Assert.True(result.Success);
        return result.Data!;
    }

    [Fact]
    public async Task Only_approved_doctors_are_listed()
    {
        AddDoctor("Amira Approved");
        AddDoctor("Pat Pending", status: DoctorStatus.Pending);
        AddDoctor("Rami Rejected", status: DoctorStatus.Rejected);
        AddDoctor("Sara Suspended", status: DoctorStatus.Suspended);

        var page = await SearchAsync(new DoctorFilter());

        Assert.Equal(1, page.Total);
        Assert.Equal("Amira Approved", Assert.Single(page.Items).Name);
    }

    [Fact]
    public async Task Name_matches_part_of_the_name_ignoring_case()
    {
        AddDoctor("Dr. Hana Samir");
        AddDoctor("Dr. Omar Fathy");

        var page = await SearchAsync(new DoctorFilter(Name: "  hANa "));

        Assert.Equal("Dr. Hana Samir", Assert.Single(page.Items).Name);
    }

    [Theory]
    [InlineData("%")]
    [InlineData("_")]
    [InlineData("[a-z]")]
    public async Task Wildcard_characters_in_the_search_are_matched_literally(string text)
    {
        AddDoctor("Dr. Hana Samir");

        var page = await SearchAsync(new DoctorFilter(Name: text));

        Assert.Equal(0, page.Total);
    }

    [Fact]
    public async Task Specialization_filter_keeps_only_that_specialty()
    {
        AddDoctor("Cara Cardio", specialization: _cardiology);
        AddDoctor("Dina Derma", specialization: _dermatology);

        var page = await SearchAsync(new DoctorFilter(SpecializationId: _dermatology.Id));

        var card = Assert.Single(page.Items);
        Assert.Equal("Dina Derma", card.Name);
        Assert.Equal("Dermatology", card.Specialty);
    }

    [Fact]
    public async Task City_matches_part_of_the_city_ignoring_case()
    {
        AddDoctor("Alex Doctor", city: "Alexandria");
        AddDoctor("Cairo Doctor", city: "Cairo");

        var page = await SearchAsync(new DoctorFilter(City: "alex"));

        Assert.Equal("Alex Doctor", Assert.Single(page.Items).Name);
    }

    [Fact]
    public async Task Results_are_sorted_by_name_and_paged()
    {
        foreach (var name in new[] { "Eman", "Bassem", "Dalia", "Amira", "Chadi" }) AddDoctor(name);

        var first = await SearchAsync(new DoctorFilter(Page: 1, PageSize: 2));
        var last = await SearchAsync(new DoctorFilter(Page: 3, PageSize: 2));

        Assert.Equal(5, first.Total);
        Assert.Equal(new[] { "Amira", "Bassem" }, first.Items.Select(i => i.Name).ToArray());
        Assert.Equal(new[] { "Eman" }, last.Items.Select(i => i.Name).ToArray());
    }

    [Theory]
    [InlineData(0, 0, 1, DoctorDiscoveryService.DefaultPageSize)]
    [InlineData(-4, -1, 1, DoctorDiscoveryService.DefaultPageSize)]
    [InlineData(1, 100_000, 1, DoctorDiscoveryService.MaxPageSize)]
    [InlineData(int.MaxValue, 12, DoctorDiscoveryService.MaxPage, 12)]
    public async Task Page_and_page_size_are_kept_in_a_safe_range(int page, int pageSize, int expectedPage, int expectedSize)
    {
        AddDoctor("Amira");

        var result = await SearchAsync(new DoctorFilter(Page: page, PageSize: pageSize));

        Assert.Equal(expectedPage, result.Page);
        Assert.Equal(expectedSize, result.PageSize);
    }

    [Fact]
    public async Task Card_shows_the_earliest_open_slot_and_ignores_past_and_taken_slots()
    {
        var doctor = AddDoctor("Amira", fee: 450m);
        _availability
            .Add(doctor.Id, ClinicToday, new SlotDto(At(1, 22), At(1, 22, 30), true))        // already in the past
            .Add(doctor.Id, ClinicToday.AddDays(1), new SlotDto(At(3, 7), At(3, 7, 30), false)) // taken
            .Open(doctor.Id, ClinicToday.AddDays(1), At(3, 9), At(3, 8))
            .Open(doctor.Id, ClinicToday.AddDays(3), At(5, 7));

        var card = Assert.Single((await SearchAsync(new DoctorFilter())).Items);

        Assert.Equal(At(3, 8), card.NextSlotUtc);
        Assert.Equal(450m, card.Fee);
    }

    [Fact]
    public async Task Next_slot_search_starts_on_the_clinic_date_and_stops_after_two_weeks()
    {
        var doctor = AddDoctor("Amira");

        var card = Assert.Single((await SearchAsync(new DoctorFilter())).Items);

        Assert.Null(card.NextSlotUtc);
        var asked = _availability.Calls.Where(c => c.DoctorId == doctor.Id).Select(c => c.Date).ToList();
        Assert.Equal(DoctorDiscoveryService.NextSlotLookaheadDays, asked.Count);
        Assert.Equal(ClinicToday, asked.First());
    }

    [Fact]
    public async Task Date_filter_lists_only_doctors_with_an_open_slot_that_day()
    {
        var busy = AddDoctor("Amira Free");
        var full = AddDoctor("Bassem Full");
        AddDoctor("Chadi None");
        var date = new DateOnly(2026, 12, 5);
        _availability
            .Open(busy.Id, date, At(5, 10), At(5, 8))
            .Add(full.Id, date, new SlotDto(At(5, 9), At(5, 9, 30), false));

        var page = await SearchAsync(new DoctorFilter(Date: date));

        Assert.Equal(1, page.Total);
        var card = Assert.Single(page.Items);
        Assert.Equal("Amira Free", card.Name);
        Assert.Equal(At(5, 8), card.NextSlotUtc);
    }

    [Fact]
    public async Task Date_filter_total_counts_matches_not_all_doctors_and_pages_over_them()
    {
        var date = new DateOnly(2026, 12, 5);
        foreach (var name in new[] { "Amira", "Bassem", "Chadi" })
        {
            var doctor = AddDoctor(name);
            _availability.Open(doctor.Id, date, At(5, 8));
        }
        AddDoctor("Dalia Without Slots");

        var second = await SearchAsync(new DoctorFilter(Date: date, Page: 2, PageSize: 2));

        Assert.Equal(3, second.Total);
        Assert.Equal(new[] { "Chadi" }, second.Items.Select(i => i.Name).ToArray());
    }

    [Fact]
    public async Task Profile_of_an_approved_doctor_has_the_weekly_hours_in_day_order()
    {
        var doctor = AddDoctor("Amira", city: "Giza", fee: 500m);
        doctor.Hospital = "Nile Clinic";
        doctor.SlotMinutes = 20;
        doctor.WorkingHours.Add(new WorkingHours { Day = DayOfWeek.Tuesday, StartTime = TimeSpan.FromHours(10), EndTime = TimeSpan.FromHours(14) });
        doctor.WorkingHours.Add(new WorkingHours { Day = DayOfWeek.Sunday, StartTime = TimeSpan.FromHours(9), EndTime = TimeSpan.FromHours(17) });
        doctor.WorkingHours.Add(new WorkingHours { Day = DayOfWeek.Friday, IsOff = true });
        _db.Db.SaveChanges();

        var result = await Service().GetProfileAsync(doctor.Id);

        Assert.True(result.Success);
        var profile = result.Data!;
        Assert.Equal("Amira", profile.Name);
        Assert.Equal("Cardiology", profile.Specialty);
        Assert.Equal("Nile Clinic", profile.Hospital);
        Assert.Equal(20, profile.SlotMinutes);
        Assert.Equal(new[] { DayOfWeek.Sunday, DayOfWeek.Tuesday, DayOfWeek.Friday }, profile.Weekly.Select(w => w.Day).ToArray());
        Assert.True(profile.Weekly.Last().IsOff);
    }

    [Theory]
    [InlineData(DoctorStatus.Pending)]
    [InlineData(DoctorStatus.Rejected)]
    [InlineData(DoctorStatus.Suspended)]
    public async Task Profile_of_a_doctor_who_is_not_approved_is_not_found(DoctorStatus status)
    {
        var doctor = AddDoctor("Hidden", status: status);

        var result = await Service().GetProfileAsync(doctor.Id);

        Assert.False(result.Success);
        Assert.Equal(ErrorCodes.NotFound, result.ErrorCode);
    }

    [Fact]
    public async Task Profile_of_an_unknown_doctor_is_not_found()
    {
        var result = await Service().GetProfileAsync(9999);

        Assert.Equal(ErrorCodes.NotFound, result.ErrorCode);
    }
}
