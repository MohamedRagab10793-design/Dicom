namespace Dicom.Api.Data.Entities;

/// <summary>Series-level rows used by QIDO-RS.</summary>
public sealed class SeriesEntity
{
    public string SeriesInstanceUid { get; set; } = string.Empty;
    public string StudyInstanceUid { get; set; } = string.Empty;
    public int? SeriesNumber { get; set; }
    public string? SeriesDescription { get; set; }
    public string? Modality { get; set; }
    public string? BodyPartExamined { get; set; }
    public int NumInstances { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public StudyEntity? Study { get; set; }
    public ICollection<InstanceEntity> Instances { get; set; } = [];
}
