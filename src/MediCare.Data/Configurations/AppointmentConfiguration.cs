using MediCare.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediCare.Data.Configurations;

// Owner: Mohamed
public class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> b)
    {
        b.HasKey(a => a.Id);
        b.Property(a => a.BookingReference).HasMaxLength(20).IsRequired();
        b.HasIndex(a => a.BookingReference).IsUnique();
        b.Property(a => a.Fee).HasPrecision(18, 2);
        b.Property(a => a.Reason).HasMaxLength(500);
        b.Property(a => a.CancelReason).HasMaxLength(500);
        b.HasOne(a => a.Doctor).WithMany(d => d.Appointments).HasForeignKey(a => a.DoctorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(a => a.Patient).WithMany(p => p.Appointments).HasForeignKey(a => a.PatientId).OnDelete(DeleteBehavior.Restrict);
        // Prevents double booking at database level. Status values: 0 Pending, 1 Confirmed, 4 Completed.
        // Rejected (2) and Cancelled (3) free the slot. Keep in sync with AppointmentStatus.
        b.HasIndex(a => new { a.DoctorId, a.StartUtc }).IsUnique().HasFilter("[Status] IN (0, 1, 4)");
        b.HasIndex(a => new { a.Status, a.StartUtc });
    }
}
