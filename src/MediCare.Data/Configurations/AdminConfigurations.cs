using MediCare.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediCare.Data.Configurations;

// Owner: Natalie
public class SpecializationConfiguration : IEntityTypeConfiguration<Specialization>
{
    public void Configure(EntityTypeBuilder<Specialization> b)
    {
        b.HasKey(s => s.Id);
        b.Property(s => s.Name).HasMaxLength(100).IsRequired();
        b.HasIndex(s => s.Name).IsUnique();
    }
}

public class ClinicSettingsConfiguration : IEntityTypeConfiguration<ClinicSettings>
{
    public void Configure(EntityTypeBuilder<ClinicSettings> b)
    {
        b.HasKey(c => c.Id);
        b.Property(c => c.ClinicName).HasMaxLength(150).IsRequired();
        b.Property(c => c.HeroImagePath).HasMaxLength(300);
        b.Property(c => c.SecondaryImagePath).HasMaxLength(300);
    }
}