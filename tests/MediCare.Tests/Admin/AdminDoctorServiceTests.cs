using MediCare.Data.Enums;
using MediCare.Services.AdminManagement;
using MediCare.Services.Contracts.Admin;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediCare.Tests.Admin;

public class AdminDoctorServiceTests
{
    [Theory]
    [InlineData(DoctorStatus.Pending, DoctorAdminAction.Approve, DoctorStatus.Approved)]
    [InlineData(DoctorStatus.Pending, DoctorAdminAction.Reject, DoctorStatus.Rejected)]
    [InlineData(DoctorStatus.Approved, DoctorAdminAction.Suspend, DoctorStatus.Suspended)]
    [InlineData(DoctorStatus.Suspended, DoctorAdminAction.Reinstate, DoctorStatus.Approved)]
    [InlineData(DoctorStatus.Rejected, DoctorAdminAction.Approve, DoctorStatus.Approved)]
    public void Allowed_transitions(DoctorStatus from, DoctorAdminAction action, DoctorStatus to)
    {
        Assert.True(DoctorStatusTransitions.TryGetTarget(from, action, out var target));
        Assert.Equal(to, target);
    }

    [Theory]
    [InlineData(DoctorStatus.Pending, DoctorAdminAction.Suspend)]
    [InlineData(DoctorStatus.Pending, DoctorAdminAction.Reinstate)]
    [InlineData(DoctorStatus.Approved, DoctorAdminAction.Approve)]
    [InlineData(DoctorStatus.Approved, DoctorAdminAction.Reject)]
    [InlineData(DoctorStatus.Suspended, DoctorAdminAction.Approve)]
    [InlineData(DoctorStatus.Rejected, DoctorAdminAction.Suspend)]
    public void Blocked_transitions(DoctorStatus from, DoctorAdminAction action) =>
        Assert.False(DoctorStatusTransitions.TryGetTarget(from, action, out _));

    private static (AdminDoctorService Svc, FakeStore Store) Build()
    {
        var store = new FakeStore(new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc));
        var notifications = new FakeNotificationService(store, NullLogger<FakeNotificationService>.Instance);
        return (new AdminDoctorService(new FakeDoctorProfileService(store), notifications, NullLogger<AdminDoctorService>.Instance), store);
    }

    [Fact]
    public async Task Suspend_saves_status_and_notifies_the_doctor()
    {
        var (svc, store) = Build();
        var result = await svc.ApplyAsync(1, DoctorAdminAction.Suspend, "dev-admin");
        Assert.True(result.Success);
        Assert.Equal(DoctorStatus.Suspended, store.Doctors.Single(d => d.Id == 1).Status);
        Assert.Contains(store.Notifications, n => n.UserId == "doc-user-1" && n.Item.Type == NotificationType.DoctorSuspended);
    }

    [Fact]
    public async Task Invalid_transition_changes_nothing()
    {
        var (svc, store) = Build();
        var before = store.Notifications.Count;
        var result = await svc.ApplyAsync(1, DoctorAdminAction.Approve, "dev-admin");
        Assert.False(result.Success);
        Assert.Equal(ErrorCodes.InvalidState, result.ErrorCode);
        Assert.Equal(DoctorStatus.Approved, store.Doctors.Single(d => d.Id == 1).Status);
        Assert.Equal(before, store.Notifications.Count);
    }

    [Fact]
    public async Task Unknown_doctor_is_not_found()
    {
        var (svc, _) = Build();
        Assert.Equal(ErrorCodes.NotFound, (await svc.ApplyAsync(999, DoctorAdminAction.Approve, null)).ErrorCode);
    }

    [Fact]
    public async Task Search_matches_name_specialty_and_city()
    {
        var (svc, _) = Build();
        Assert.Contains(await svc.ListAsync(null, "alexandria"), d => d.Id == 6);
        Assert.All(await svc.ListAsync(DoctorStatus.Approved, "cardio"), d => Assert.Equal("Cardiology", d.Specialty));
    }
}
