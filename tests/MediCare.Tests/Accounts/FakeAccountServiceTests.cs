using MediCare.Data.Enums;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Dtos;
using MediCare.Services.Fakes;

namespace MediCare.Tests.Accounts;

// Fake account registration follows the same clinic settings as the real Identity service.
public class FakeAccountServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc);

    private static (FakeStore Store, FakeAccountService Accounts, FakeDoctorProfileService Doctors) Build()
    {
        var store = new FakeStore(Now);
        var doctors = new FakeDoctorProfileService(store);
        var accounts = new FakeAccountService(store, doctors, new FakeClinicSettingsService(store));
        return (store, accounts, doctors);
    }

    private static RegisterDoctorRequest DoctorRequest(string email, string license) =>
        new("Dr Fake Test", email, "+201001234567", "StrongPass1!", 1, "Cairo", 400m, license);

    [Fact]
    public async Task RegisterDoctor_stays_pending_and_uses_default_slot_when_manual_approval_is_on()
    {
        var (store, accounts, doctors) = Build();
        store.Settings = store.Settings with { DefaultSlotMinutes = 25, ApproveDoctorsManually = true };

        var result = await accounts.RegisterDoctorAsync(DoctorRequest("fake.manual@example.test", "LIC-FAKE-MANUAL"));

        Assert.True(result.Success, result.Message);
        var profile = store.Doctors.Single(d => d.UserId == result.Data);
        Assert.Equal(DoctorStatus.Pending, profile.Status);
        Assert.Equal(25, profile.SlotMinutes);
        Assert.Equal(25, store.Schedules[profile.Id].SlotMinutes);

        var signIn = await accounts.SignInAsync(new SignInRequest("fake.manual@example.test", "StrongPass1!"));
        Assert.False(signIn.Success);
        Assert.Equal(ErrorCodes.NotAllowed, signIn.ErrorCode);

        var detail = await doctors.GetForAdminAsync(profile.Id);
        Assert.True(detail.Success, detail.Message);
        Assert.Equal("fake.manual@example.test", detail.Data!.Email);
        Assert.Equal("+201001234567", detail.Data.Phone);
        Assert.Equal("LIC-FAKE-MANUAL", detail.Data.LicenseNumber);
    }

    [Fact]
    public async Task RegisterDoctor_is_auto_approved_and_signs_in_when_manual_approval_is_off()
    {
        var (store, accounts, doctors) = Build();
        store.Settings = store.Settings with { DefaultSlotMinutes = 15, ApproveDoctorsManually = false };

        var result = await accounts.RegisterDoctorAsync(DoctorRequest("fake.auto@example.test", "LIC-FAKE-AUTO"));

        Assert.True(result.Success, result.Message);
        var profile = store.Doctors.Single(d => d.UserId == result.Data);
        Assert.Equal(DoctorStatus.Approved, profile.Status);
        Assert.Equal(15, profile.SlotMinutes);
        Assert.Equal(15, store.Schedules[profile.Id].SlotMinutes);

        var signIn = await accounts.SignInAsync(new SignInRequest("fake.auto@example.test", "StrongPass1!"));
        Assert.True(signIn.Success, signIn.Message);
        Assert.Equal("/Dashboard/Doctor", signIn.Data!.RedirectPath);

        var detail = await doctors.GetForAdminAsync(profile.Id);
        Assert.True(detail.Success, detail.Message);
        Assert.Equal("fake.auto@example.test", detail.Data!.Email);
        Assert.Equal("+201001234567", detail.Data.Phone);
        Assert.Equal("LIC-FAKE-AUTO", detail.Data.LicenseNumber);
    }
}
