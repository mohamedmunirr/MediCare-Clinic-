using System.ComponentModel.DataAnnotations;

namespace MediCare.Web.ViewModels;

public class CreatePrescriptionViewModel
{
    // Null when the prescription is issued directly for a patient without a visit record.
    public int? MedicalRecordId { get; set; }

    [StringLength(500)]
    public string? Diagnosis { get; set; }

    [StringLength(1000)]
    public string? Notes { get; set; }

    [Range(1, 365)]
    public int ValidDays { get; set; } = 30;

    public List<PrescriptionItemInputModel> Items { get; set; } = new()
    {
        new PrescriptionItemInputModel()
    };
}

public class PrescriptionItemInputModel
{
    [Required]
    public string Medication { get; set; } = string.Empty;

    [Required]
    public string Dosage { get; set; } = string.Empty;

    [Required]
    public string Frequency { get; set; } = string.Empty;

    [Range(1, 365)]
    public int DurationDays { get; set; } = 7;
}