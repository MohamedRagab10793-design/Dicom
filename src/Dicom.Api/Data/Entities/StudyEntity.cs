namespace Dicom.Api.Data.Entities;

/// <summary>Study-level rows used by QIDO-RS.</summary>
public sealed class StudyEntity
{
    public string StudyInstanceUid { get; set; } = string.Empty;
    public string? PatientId { get; set; }
    public string? PatientName { get; set; }
    public string? PatientBirthDate { get; set; }
    public string? PatientSex { get; set; }
    public string? StudyDate { get; set; }
    public string? StudyTime { get; set; }
    public string? AccessionNumber { get; set; }
    public string? StudyId { get; set; }
    public string? StudyDescription { get; set; }

    /// <summary>Backslash-separated list of modalities in the study.</summary>
    public string? ModalitiesInStudy { get; set; }

    public string? ReferringPhysicianName { get; set; }
    public string? InstitutionName { get; set; }
    public int NumSeries { get; set; }
    public int NumInstances { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public ICollection<SeriesEntity> Series { get; set; } = [];
}
