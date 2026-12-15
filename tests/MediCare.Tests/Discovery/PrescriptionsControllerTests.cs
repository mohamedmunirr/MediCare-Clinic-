using System.Security.Claims;
using MediCare.Services.Contracts.Accounts;
using MediCare.Services.Contracts.Common;
using MediCare.Services.Contracts.Doctors;
using MediCare.Services.Contracts.Dtos;
using MediCare.Web.Controllers;
using MediCare.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediCare.Tests.Discovery;

public class PrescriptionsControllerTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);

    private sealed class StubPatientService : IPatientService
    {
        public ServiceResult<PatientProfileDto> Result { get; set; } = ServiceResult<PatientProfileDto>.Ok(
            new PatientProfileDto(1, "pat-user-1", "Ahmed Mansour", "ahmed@example.com", "+201000000001", null, "A+", null, null, true));

        public Task<ServiceResult<PatientProfileDto>> GetProfileAsync(int patientId, CancellationToken ct = default) =>
            Task.FromResult(Result);

        public Task<ServiceResult<PatientProfileDto>> GetByUserIdAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(Result);

        public Task<ServiceResult> UpdateProfileAsync(int patientId, UpdatePatientProfileRequest request, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ServiceResult> SetAccessAsync(int patientId, bool active, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<PagedResult<PatientProfileDto>> SearchAsync(string? query, bool? active, int page = 1, int pageSize = 20, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class StubPrescriptionService : IPrescriptionService
    {
        public IReadOnlyList<PrescriptionDto> History { get; set; } = Array.Empty<PrescriptionDto>();
        public ServiceResult<PrescriptionDto> PrintResult { get; set; } = ServiceResult<PrescriptionDto>.Fail(ErrorCodes.NotFound);
        public Exception? ThrowOnList { get; set; }
        public Exception? ThrowOnPrint { get; set; }

        public Task<IReadOnlyList<PrescriptionDto>> GetForPatientAsync(int patientId, CancellationToken ct = default)
        {
            if (ThrowOnList is not null) throw ThrowOnList;
            return Task.FromResult(History);
        }

        public Task<ServiceResult<PrescriptionDto>> GetPrintDataAsync(int prescriptionId, CancellationToken ct = default)
        {
            if (ThrowOnPrint is not null) throw ThrowOnPrint;
            return Task.FromResult(PrintResult);
        }

        public Task<ServiceResult<PrescriptionDto>> CreateAsync(int doctorId, CreatePrescriptionRequest request, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private static PrescriptionsController CreateController(IPatientService patients, IPrescriptionService prescriptions)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "pat-user-1"),
            new Claim(ClaimTypes.Role, Roles.Patient),
            new Claim("patient_id", "1")
        }, "Test"));

        return new PrescriptionsController(patients, prescriptions, NullLogger<PrescriptionsController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = user }
            }
        };
    }

    [Fact]
    public void Prescriptions_controller_requires_Patient_role()
    {
        var attr = Assert.Single(typeof(PrescriptionsController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>());
        Assert.Equal(Roles.Patient, attr.Roles);
    }

    [Fact]
    public async Task Index_orders_prescription_history_newest_first()
    {
        var older = new PrescriptionDto(1, "RX-10001", 10, Now.AddDays(-10), 14, null, "Dr. Salma Hassan", "Ahmed Mansour", "Migraine", Array.Empty<PrescriptionItemDto>());
        var newer = new PrescriptionDto(2, "RX-10002", 11, Now.AddDays(-1), 30, "After food", "Dr. Youssef Adel", "Ahmed Mansour", "Hypertension",
            new[] { new PrescriptionItemDto("Lisinopril", "10 mg", "Once daily", 30) });
        var controller = CreateController(new StubPatientService(), new StubPrescriptionService { History = new[] { older, newer } });

        var action = Assert.IsType<ViewResult>(await controller.Index(CancellationToken.None));
        var vm = Assert.IsType<PrescriptionHistoryViewModel>(action.Model);

        Assert.Null(vm.Error);
        Assert.Equal("Ahmed Mansour", vm.PatientName);
        Assert.Equal(new[] { "RX-10002", "RX-10001" }, vm.Prescriptions.Select(p => p.Number).ToArray());
    }

    [Fact]
    public async Task Index_returns_error_state_when_prescription_service_throws()
    {
        var controller = CreateController(
            new StubPatientService(),
            new StubPrescriptionService { ThrowOnList = new InvalidOperationException("DB unavailable") });

        var action = Assert.IsType<ViewResult>(await controller.Index(CancellationToken.None));
        var vm = Assert.IsType<PrescriptionHistoryViewModel>(action.Model);

        Assert.NotNull(vm.Error);
        Assert.Empty(vm.Prescriptions);
    }

    [Fact]
    public async Task Print_loads_prescription_data_and_history()
    {
        var rx = new PrescriptionDto(8, "RX-10008", 5, Now, 30, "Reduce sodium intake.",
            "Dr. Youssef Adel", "Ahmed Mansour", "Mild hypertension",
            new[]
            {
                new PrescriptionItemDto("Atorvastatin", "20 mg", "Once daily, evening", 30),
                new PrescriptionItemDto("Aspirin", "75 mg", "After dinner", 14)
            });
        var controller = CreateController(
            new StubPatientService(),
            new StubPrescriptionService
            {
                PrintResult = ServiceResult<PrescriptionDto>.Ok(rx),
                History = new[] { rx }
            });

        var action = Assert.IsType<ViewResult>(await controller.Print(8, CancellationToken.None));
        var vm = Assert.IsType<PrescriptionPrintViewModel>(action.Model);

        Assert.Equal(StatusCodes.Status200OK, controller.Response.StatusCode);
        Assert.Null(vm.ErrorTitle);
        Assert.Equal("RX-10008", vm.Prescription!.Number);
        Assert.Equal(2, vm.Prescription.Items.Count);
        Assert.Single(vm.History);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task Print_rejects_non_positive_id_with_404(int id)
    {
        var controller = CreateController(new StubPatientService(), new StubPrescriptionService());

        var action = Assert.IsType<ViewResult>(await controller.Print(id, CancellationToken.None));
        var vm = Assert.IsType<PrescriptionPrintViewModel>(action.Model);

        Assert.Equal(StatusCodes.Status404NotFound, controller.Response.StatusCode);
        Assert.NotNull(vm.ErrorTitle);
        Assert.Null(vm.Prescription);
    }

    [Fact]
    public async Task Print_maps_NotFound_and_NotAllowed_from_service()
    {
        var missingController = CreateController(
            new StubPatientService(),
            new StubPrescriptionService { PrintResult = ServiceResult<PrescriptionDto>.Fail(ErrorCodes.NotFound) });
        var missingView = Assert.IsType<ViewResult>(await missingController.Print(999, CancellationToken.None));
        var missingVm = Assert.IsType<PrescriptionPrintViewModel>(missingView.Model);
        Assert.Equal(StatusCodes.Status404NotFound, missingController.Response.StatusCode);
        Assert.NotNull(missingVm.ErrorTitle);

        var forbiddenController = CreateController(
            new StubPatientService(),
            new StubPrescriptionService { PrintResult = ServiceResult<PrescriptionDto>.Fail(ErrorCodes.NotAllowed) });
        var forbiddenView = Assert.IsType<ViewResult>(await forbiddenController.Print(999, CancellationToken.None));
        var forbiddenVm = Assert.IsType<PrescriptionPrintViewModel>(forbiddenView.Model);
        Assert.Equal(StatusCodes.Status403Forbidden, forbiddenController.Response.StatusCode);
        Assert.NotNull(forbiddenVm.ErrorTitle);
    }

    [Fact]
    public async Task Print_returns_500_friendly_error_when_service_throws()
    {
        var controller = CreateController(
            new StubPatientService(),
            new StubPrescriptionService { ThrowOnPrint = new InvalidOperationException("Boom") });

        var action = Assert.IsType<ViewResult>(await controller.Print(1, CancellationToken.None));
        var vm = Assert.IsType<PrescriptionPrintViewModel>(action.Model);

        Assert.Equal(StatusCodes.Status500InternalServerError, controller.Response.StatusCode);
        Assert.NotNull(vm.ErrorTitle);
        Assert.Null(vm.Prescription);
    }
}
