using System.Text;
using FellowOakDicom;
using FellowOakDicom.Imaging.Codec;
using Dicom.Api.Models;
using Dicom.Api.Options;
using Microsoft.Extensions.Options;

namespace Dicom.Api.Services;

/// <summary>Result of a successful DICOM read / anonymize / compress / save operation.</summary>
public sealed record DicomProcessResult(
    byte[] Content,
    string FileName,
    string OriginalTransferSyntax,
    string OutputTransferSyntax,
    bool Anonymized,
    bool PrivateTagsRemoved,
    bool CompressionApplied,
    long OriginalSizeBytes,
    long OutputSizeBytes,
    string? SopInstanceUid,
    string? StudyInstanceUid,
    string? SeriesInstanceUid);

/// <summary>Lightweight, read-only view of a DICOM file.</summary>
public sealed record DicomMetadata(
    string FileName,
    long FileSizeBytes,
    string TransferSyntax,
    string? SopClassUid,
    string? Modality,
    string? PatientName,
    string? PatientId,
    string? StudyDate,
    string? StudyInstanceUid,
    string? SeriesInstanceUid,
    string? SopInstanceUid,
    int? Rows,
    int? Columns,
    int? BitsAllocated,
    string? PhotometricInterpretation,
    int? NumberOfFrames,
    int TagCount,
    bool HasPixelData);

public interface IDicomProcessingService
{
    Task<DicomProcessResult> ProcessAsync(
        Stream input,
        string fileName,
        bool anonymize,
        bool removePrivateTags,
        string? transferSyntax,
        CancellationToken cancellationToken = default);

    Task<DicomProcessResult> CompressAsync(
        Stream input,
        string fileName,
        DicomCompressionType compressionType,
        CancellationToken cancellationToken = default);

    Task<DicomMetadata> InspectAsync(Stream input, string fileName, CancellationToken cancellationToken = default);
}

/// <summary>
/// Reads DICOM files, optionally anonymizes them and/or re-encodes the pixel data,
/// then serializes the result back to a .dcm stream.
/// </summary>
public sealed class DicomProcessingService : IDicomProcessingService
{
    /// <summary>Tags that directly or indirectly identify the patient or the source institution.</summary>
    private static readonly DicomTag[] PhiTags =
    [
        DicomTag.PatientName,
        DicomTag.PatientID,
        DicomTag.IssuerOfPatientID,
        DicomTag.OtherPatientIDsSequence,
        DicomTag.PatientBirthDate,
        DicomTag.PatientBirthTime,
        DicomTag.PatientSex,
        DicomTag.PatientAge,
        DicomTag.PatientSize,
        DicomTag.PatientWeight,
        DicomTag.PatientAddress,
        DicomTag.PatientTelephoneNumbers,
        DicomTag.PatientMotherBirthName,
        DicomTag.PatientComments,
        DicomTag.PatientState,
        DicomTag.PatientReligiousPreference,
        DicomTag.PatientInsurancePlanCodeSequence,
        DicomTag.PatientPrimaryLanguageCodeSequence,
        DicomTag.AccessionNumber,
        DicomTag.StudyID,
        DicomTag.ReferringPhysicianName,
        DicomTag.ReferringPhysicianAddress,
        DicomTag.ReferringPhysicianTelephoneNumbers,
        DicomTag.PerformingPhysicianName,
        DicomTag.PhysiciansOfRecord,
        DicomTag.NameOfPhysiciansReadingStudy,
        DicomTag.OperatorsName,
        DicomTag.RequestingPhysician,
        DicomTag.RequestingService,
        DicomTag.RequestedProcedureID,
        DicomTag.ScheduledPerformingPhysicianName,
        DicomTag.AdmittingDiagnosesDescription,
        DicomTag.InstitutionName,
        DicomTag.InstitutionAddress,
        DicomTag.InstitutionalDepartmentName,
        DicomTag.InstitutionCodeSequence,
        DicomTag.StationName,
        DicomTag.DeviceSerialNumber,
        DicomTag.ManufacturerModelName,
        DicomTag.SoftwareVersions,
        DicomTag.StudyDescription,
        DicomTag.SeriesDescription,
        DicomTag.ImageComments,
        DicomTag.ProtocolName,
        DicomTag.CommentsOnThePerformedProcedureStep
    ];

    private readonly DicomOptions _options;
    private readonly ILogger<DicomProcessingService> _logger;
    private readonly ITranscoderManager _transcoderManager;

    public DicomProcessingService(
        IOptions<DicomOptions> options,
        ITranscoderManager transcoderManager,
        ILogger<DicomProcessingService> logger)
    {
        _options = options.Value;
        _transcoderManager = transcoderManager;
        _logger = logger;
    }

    public Task<DicomProcessResult> ProcessAsync(
        Stream input,
        string fileName,
        bool anonymize,
        bool removePrivateTags,
        string? transferSyntax,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var requestedSyntax = string.IsNullOrWhiteSpace(transferSyntax) ? _options.DefaultTransferSyntax : transferSyntax;
        var targetSyntax = DicomTransferSyntaxes.Resolve(requestedSyntax, out var syntaxError);
        if (syntaxError is not null)
        {
            throw new DicomProcessingException(StatusCodes.Status400BadRequest, syntaxError);
        }

        var originalSize = input.CanSeek ? input.Length : 0;

        var dicom = Open(input, fileName);
        var originalSyntax = dicom.Dataset.InternalTransferSyntax;

        var didAnonymize = false;
        var didRemovePrivateTags = false;

        if (anonymize)
        {
            var anonymizer = new DicomAnonymizer();
            anonymizer.AnonymizeInPlace(dicom);

            foreach (var tag in PhiTags)
            {
                dicom.Dataset.Remove(tag);
            }

            dicom.Dataset.AddOrUpdate(DicomTag.PatientIdentityRemoved, "YES");
            dicom.Dataset.AddOrUpdate(DicomTag.DeidentificationMethod, "Basic Profile + explicit PHI tags");
            didAnonymize = true;
        }

        if (removePrivateTags)
        {
            var privateTags = dicom.Dataset
                .Where(item => item.Tag.IsPrivate)
                .Select(item => item.Tag)
                .ToList();

            foreach (var tag in privateTags)
            {
                dicom.Dataset.Remove(tag);
            }

            didRemovePrivateTags = privateTags.Count > 0;
        }

        var compressionApplied = true;
        if (targetSyntax is not null)
        {
            (dicom, compressionApplied) = Transcode(dicom, targetSyntax, fileName);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var content = Save(dicom, fileName);
        _logger.LogInformation(
            "Processed {FileName}: {OriginalSyntax} -> {OutputSyntax}, anonymized={Anonymized}, privateTagsRemoved={PrivateTagsRemoved}, {OriginalSize} -> {OutputSize} bytes",
            fileName,
            originalSyntax.UID.UID,
            dicom.Dataset.InternalTransferSyntax.UID.UID,
            didAnonymize,
            didRemovePrivateTags,
            originalSize,
            content.LongLength);

        return Task.FromResult(new DicomProcessResult(
            content,
            BuildOutputFileName(fileName),
            originalSyntax.UID.Name,
            dicom.Dataset.InternalTransferSyntax.UID.Name,
            didAnonymize,
            didRemovePrivateTags,
            compressionApplied,
            originalSize,
            content.LongLength,
            GetString(dicom.Dataset, DicomTag.SOPInstanceUID),
            GetString(dicom.Dataset, DicomTag.StudyInstanceUID),
            GetString(dicom.Dataset, DicomTag.SeriesInstanceUID)));
    }

    public Task<DicomProcessResult> CompressAsync(
        Stream input,
        string fileName,
        DicomCompressionType compressionType,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var targetSyntax = DicomTransferSyntaxes.ToTransferSyntax(compressionType);
        var originalSize = input.CanSeek ? input.Length : 0;

        var dicom = Open(input, fileName);
        var originalSyntax = dicom.Dataset.InternalTransferSyntax;

        // Non-image objects (SR, KOS, PR, ...) have no pixel data to compress.
        if (!dicom.Dataset.Contains(DicomTag.PixelData))
        {
            throw new DicomProcessingException(
                StatusCodes.Status422UnprocessableEntity,
                $"'{fileName}' has no pixel data, so it cannot be compressed with {compressionType}.");
        }

        var (compressed, compressionApplied) = Transcode(dicom, targetSyntax, fileName);

        cancellationToken.ThrowIfCancellationRequested();

        var content = Save(compressed, fileName);
        _logger.LogInformation(
            "Compressed {FileName} with {CompressionType}: {OriginalSyntax} -> {OutputSyntax}, {OriginalSize} -> {OutputSize} bytes",
            fileName,
            compressionType,
            originalSyntax.UID.Name,
            compressed.Dataset.InternalTransferSyntax.UID.Name,
            originalSize,
            content.LongLength);

        return Task.FromResult(new DicomProcessResult(
            content,
            BuildOutputFileName(fileName),
            originalSyntax.UID.Name,
            compressed.Dataset.InternalTransferSyntax.UID.Name,
            false,
            false,
            compressionApplied,
            originalSize,
            content.LongLength,
            GetString(compressed.Dataset, DicomTag.SOPInstanceUID),
            GetString(compressed.Dataset, DicomTag.StudyInstanceUID),
            GetString(compressed.Dataset, DicomTag.SeriesInstanceUID)));
    }

    public Task<DicomMetadata> InspectAsync(Stream input, string fileName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var size = input.CanSeek ? input.Length : 0;
        var dicom = Open(input, fileName);
        var ds = dicom.Dataset;

        cancellationToken.ThrowIfCancellationRequested();

        var f = ds.ToList();


        return Task.FromResult(new DicomMetadata(
            fileName,
            size,
            ds.InternalTransferSyntax.UID.Name,
            GetString(ds, DicomTag.SOPClassUID),
            GetString(ds, DicomTag.Modality),
            GetString(ds, DicomTag.PatientName),
            GetString(ds, DicomTag.PatientID),
            GetString(ds, DicomTag.StudyDate),
            GetString(ds, DicomTag.StudyInstanceUID),
            GetString(ds, DicomTag.SeriesInstanceUID),
            GetString(ds, DicomTag.SOPInstanceUID),
            GetInt(ds, DicomTag.Rows),
            GetInt(ds, DicomTag.Columns),
            GetInt(ds, DicomTag.BitsAllocated),
            GetString(ds, DicomTag.PhotometricInterpretation),
            GetInt(ds, DicomTag.NumberOfFrames),
            ds.Count(),
            ds.Contains(DicomTag.PixelData)));
    }

    private (DicomFile File, bool Applied) Transcode(DicomFile dicom, DicomTransferSyntax targetSyntax, string fileName)
    {
        var currentSyntax = dicom.Dataset.InternalTransferSyntax;

        // Non-image objects (SR, KOS, PR, ...) have no pixel data to compress.
        if (!dicom.Dataset.Contains(DicomTag.PixelData))
        {
            _logger.LogInformation("{FileName} has no pixel data; transfer syntax left unchanged.", fileName);
            return (dicom, false);
        }

        if (currentSyntax == targetSyntax)
        {
            return (dicom, false);
        }

        if (!DicomTransferSyntaxes.CanTranscode(currentSyntax, targetSyntax, _transcoderManager))
        {
            throw new DicomProcessingException(
                StatusCodes.Status400BadRequest,
                $"Cannot transcode from '{currentSyntax.UID.Name}' to '{targetSyntax.UID.Name}'. " +
                "The required codec is not registered or the target syntax is uncompressed.");
        }

        try
        {
            var transcoder = new DicomTranscoder(currentSyntax, targetSyntax);
            var transcoded = transcoder.Transcode(dicom);
            _logger.LogInformation("Transcoded {FileName} from {From} to {To}", fileName, currentSyntax.UID.Name, targetSyntax.UID.Name);
            return (transcoded, true);
        }
        catch (Exception ex) when (ex is not DicomProcessingException)
        {
            throw new DicomProcessingException(
                StatusCodes.Status422UnprocessableEntity,
                $"Pixel data could not be transcoded from '{currentSyntax.UID.Name}' to '{targetSyntax.UID.Name}': {ex.Message}. " +
                "Some syntaxes are not allowed for this image (for example JPEG 2000 on multi-frame or 16-bit data).",
                ex);
        }
    }

    private static byte[] Save(DicomFile dicom, string fileName)
    {
        using var output = new MemoryStream();
        try
        {
            dicom.Save(output);
        }
        catch (Exception ex)
        {
            throw new DicomProcessingException(
                StatusCodes.Status500InternalServerError,
                $"'{fileName}' could not be saved after processing: {ex.Message}",
                ex);
        }

        return output.ToArray();
    }

    private static DicomFile Open(Stream input, string fileName)
    {
        try
        {
            if (input.CanSeek)
            {
                input.Position = 0;
            }

            return DicomFile.Open(input, readOption: FileReadOption.ReadAll);
        }
        catch (Exception ex) when (ex is DicomFileException or DicomDataException or IOException)
        {
            throw new DicomProcessingException(
                StatusCodes.Status400BadRequest,
                $"'{fileName}' is not a readable DICOM file: {ex.Message}",
                ex);
        }
    }

    private static string BuildOutputFileName(string fileName)
    {
        var baseName = Path.GetFileNameWithoutExtension(fileName);
        if (string.IsNullOrWhiteSpace(baseName))
        {
            baseName = "result";
        }

        var safe = new StringBuilder(baseName.Length);
        foreach (var c in baseName)
        {
            safe.Append(char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_');
        }

        return $"{safe}.dcm";
    }

    private static string? GetString(DicomDataset dataset, DicomTag tag)
    {
        if (!dataset.TryGetString(tag, out var value) || string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim();
    }

    private static int? GetInt(DicomDataset dataset, DicomTag tag)
    {
        if (!dataset.TryGetSingleValue(tag, out int value))
        {
            return null;
        }

        return value;
    }
}
