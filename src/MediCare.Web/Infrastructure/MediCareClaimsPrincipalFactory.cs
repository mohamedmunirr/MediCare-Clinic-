using System.Security.Claims;
using MediCare.Data;
using MediCare.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MediCare.Web.Infrastructure;

/// <summary>Adds the existing patient_id/doctor_id claims expected by the team's controllers.</summary>
public sealed class MediCareClaimsPrincipalFactory : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>
{
    private readonly ApplicationDbContext _db;

    public MediCareClaimsPrincipalFactory(UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager, IOptions<IdentityOptions> options, ApplicationDbContext db)
        : base(userManager, roleManager, options) => _db = db;

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        var existingName = identity.FindFirst(Options.ClaimsIdentity.UserNameClaimType);
        if (existingName is not null) identity.RemoveClaim(existingName);
        identity.AddClaim(new Claim(Options.ClaimsIdentity.UserNameClaimType, user.FullName));

        var patientId = await _db.PatientProfiles.AsNoTracking().Where(x => x.UserId == user.Id)
            .Select(x => (int?)x.Id).SingleOrDefaultAsync();
        if (patientId is not null) identity.AddClaim(new Claim("patient_id", patientId.Value.ToString()));

        var doctorId = await _db.DoctorProfiles.AsNoTracking().Where(x => x.UserId == user.Id)
            .Select(x => (int?)x.Id).SingleOrDefaultAsync();
        if (doctorId is not null) identity.AddClaim(new Claim("doctor_id", doctorId.Value.ToString()));
        return identity;
    }
}
