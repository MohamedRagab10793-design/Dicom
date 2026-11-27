using Dicom.Api.Models.Store;
using FellowOakDicom;

namespace Dicom.Api.Services.Store;

/// <summary>Read/write access to the DICOM store (pixels on disk, metadata in PostgreSQL).</summary>
public interface IDicomStore
{
    Task<StoreIngestResult> IngestAsync(DicomFile file, byte[] content, CancellationToken cancellationToken = default);

    Task<StudyRecord?> GetStudyAsync(string studyInstanceUid, CancellationToken cancellationToken = default);
    Task<SeriesRecord?> GetSeriesAsync(string studyInstanceUid, string seriesInstanceUid, CancellationToken cancellationToken = default);
    Task<InstanceRecord?> GetInstanceAsync(string studyInstanceUid, string seriesInstanceUid, string sopInstanceUid, CancellationToken cancellationToken = default);
    Task<InstanceRecord?> GetInstanceAsync(string sopInstanceUid, CancellationToken cancellationToken = default);

    Task<QueryResult<StudyRecord>> QueryStudiesAsync(DicomWebQuery query, CancellationToken cancellationToken = default);
    Task<QueryResult<SeriesRecord>> QuerySeriesAsync(string studyInstanceUid, DicomWebQuery query, CancellationToken cancellationToken = default);
    Task<QueryResult<InstanceRecord>> QueryInstancesAsync(string? studyInstanceUid, string? seriesInstanceUid, DicomWebQuery query, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InstanceRecord>> GetStudyInstancesAsync(string studyInstanceUid, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<InstanceRecord>> GetSeriesInstancesAsync(string studyInstanceUid, string seriesInstanceUid, CancellationToken cancellationToken = default);

    Task<byte[]> ReadBytesAsync(InstanceRecord instance, CancellationToken cancellationToken = default);
    Task<DicomFile> OpenAsync(InstanceRecord instance, CancellationToken cancellationToken = default);

    Task<int> CountInstancesAsync(CancellationToken cancellationToken = default);
}
