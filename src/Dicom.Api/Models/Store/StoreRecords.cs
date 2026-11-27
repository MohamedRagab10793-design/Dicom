namespace Dicom.Api.Models.Store;

/// <summary>Study-level attributes kept in PostgreSQL for QIDO-RS.</summary>
public sealed class StudyRecord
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
    public string? ModalitiesInStudy { get; set; }
    public string? ReferringPhysicianName { get; set; }
    public string? InstitutionName { get; set; }
    public int NumSeries { get; set; }
    public int NumInstances { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Series-level attributes kept in PostgreSQL for QIDO-RS.</summary>
public sealed class SeriesRecord
{
    public string SeriesInstanceUid { get; set; } = string.Empty;
    public string StudyInstanceUid { get; set; } = string.Empty;
    public int? SeriesNumber { get; set; }
    public string? SeriesDescription { get; set; }
    public string? Modality { get; set; }
    public string? BodyPartExamined { get; set; }
    public int NumInstances { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>Instance-level attributes kept in PostgreSQL for QIDO-RS and metadata lookups.</summary>
public sealed class InstanceRecord
{
    public string SopInstanceUid { get; set; } = string.Empty;
    public string SeriesInstanceUid { get; set; } = string.Empty;
    public string StudyInstanceUid { get; set; } = string.Empty;
    public string? SopClassUid { get; set; }
    public int? InstanceNumber { get; set; }
    public string? TransferSyntaxUid { get; set; }
    public int? Rows { get; set; }
    public int? Columns { get; set; }
    public int? NumberOfFrames { get; set; }
    public int? BitsAllocated { get; set; }
    public string? PhotometricInterpretation { get; set; }
    public string? FilePath { get; set; }
    public long FileSize { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>Result of a store operation.</summary>
public sealed record StoreIngestResult(
    string StudyInstanceUid,
    string SeriesInstanceUid,
    string SopInstanceUid,
    bool Replaced,
    long FileSize);

/// <summary>Paged list returned by the QIDO query helpers.</summary>
public sealed record QueryResult<T>(IReadOnlyList<T> Items, int Total, int Offset, int Limit);
