namespace Dicom.Api.Data.Entities;

/// <summary>Instance-level rows used by QIDO-RS and WADO-RS lookups.</summary>
public sealed class InstanceEntity
{
    public string SopInstanceUid { get; set; } = string.Empty;
    public string SeriesInstanceUid { get; set; } = string.Empty;

    /// <summary>Denormalized for study-wide instance queries.</summary>
    public string StudyInstanceUid { get; set; } = string.Empty;

    public string? SopClassUid { get; set; }
    public int? InstanceNumber { get; set; }
    public string? TransferSyntaxUid { get; set; }
    public int? Rows { get; set; }
    public int? Columns { get; set; }
    public int? NumberOfFrames { get; set; }
    public int? BitsAllocated { get; set; }
    public string? PhotometricInterpretation { get; set; }
    public string FilePath { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public SeriesEntity? Series { get; set; }
}
