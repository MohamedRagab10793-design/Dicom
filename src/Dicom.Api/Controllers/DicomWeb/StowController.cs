using System.Text.Json.Nodes;
using Dicom.Api.Models;
using Dicom.Api.Services;
using Dicom.Api.Services.DicomWeb;
using Dicom.Api.Services.Store;
using FellowOakDicom;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace Dicom.Api.Controllers.DicomWeb;

/// <summary>STOW-RS store endpoints (PS3.18 10.5).</summary>
[ApiController]
[Route("dicomweb")]
public sealed class StowController : ControllerBase
{
    private readonly IDicomStore _store;
    private readonly IDicomProcessingService _processing;
    private readonly ILogger<StowController> _logger;

    public StowController(
        IDicomStore store,
        IDicomProcessingService processing,
        ILogger<StowController> logger)
    {
        _store = store;
        _processing = processing;
        _logger = logger;
    }

    [HttpPost("studies")]
    [HttpPost("studies/{studyInstanceUid}")]
    [HttpPost("studies/{studyInstanceUid}/series")]
    [HttpPost("studies/{studyInstanceUid}/series/{seriesInstanceUid}")]
    [HttpPost("studies/{studyInstanceUid}/series/{seriesInstanceUid}/instances")]
    [HttpPost("series")]
    [HttpPost("instances")]
    [RequestSizeLimit(2L * 1024 * 1024 * 1024)]
    public async Task<IActionResult> Store(
        string? studyInstanceUid,
        string? seriesInstanceUid,
        CancellationToken cancellationToken)
    {
        var anonymize = bool.TryParse(Request.Query["anonymize"], out var parsed) && parsed;

        DicomCompressionType? compressionType = null;
        if (Request.Query.TryGetValue("compressionType", out var compStr) &&
            Enum.TryParse<DicomCompressionType>(compStr, ignoreCase: true, out var compParsed))
        {
            compressionType = compParsed;
        }
        var referenced = new JsonArray();
        var failed = new JsonArray();

        await foreach (var payload in ReadDicomPayloadsAsync(cancellationToken))
        {
            try
            {
                if (payload.File is null)
                {
                    AddFailure(failed, payload, DicomFailureReason.ProcessingFailure);
                    continue;
                }

                var dataset = payload.File.Dataset;
                var i = dataset.InternalTransferSyntax.UID; 
                var D = DicomTransferSyntaxes.Known.FirstOrDefault(x => x.Uid == i.UID);
                if (!D.IsCompressed)
                {
                    AddFailure(failed, payload, DicomFailureReason.ProcessingFailure);
                    continue;
                }

                var losslessCompressionTypes = new[]
                {
                    DicomCompressionType.Jpeg2000Lossless,
                    DicomCompressionType.Htj2kLossless,
                    DicomCompressionType.Htj2kLosslessRpcl,
                    DicomCompressionType.JpegLsLossless,
                    DicomCompressionType.JpegLossless,
                    DicomCompressionType.JpegLosslessSv1,
                    DicomCompressionType.RleLossless
                };
                if (!D.IsLossy && compressionType.HasValue && losslessCompressionTypes.Contains(compressionType.Value))
                {
                    AddFailure(failed, payload, DicomFailureReason.ProcessingFailure);
                    continue;
                }


                if (!string.IsNullOrWhiteSpace(studyInstanceUid) &&
                    dataset.GetSingleValueOrDefault(DicomTag.StudyInstanceUID, string.Empty) != studyInstanceUid)
                {
                    AddFailure(failed, payload, DicomFailureReason.StudyMismatch);
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(seriesInstanceUid) &&
                    dataset.GetSingleValueOrDefault(DicomTag.SeriesInstanceUID, string.Empty) != seriesInstanceUid)
                {
                    AddFailure(failed, payload, DicomFailureReason.SeriesMismatch);
                    continue;
                }

                var bytes = payload.Bytes;
                var file = payload.File;

                if (anonymize)
                {
                    await using var input = new MemoryStream(bytes);
                    var result = await _processing.ProcessAsync(
                        input, "stow.dcm", anonymize: true, removePrivateTags: true,
                        transferSyntax: null, cancellationToken);
                    bytes = result.Content;
                    await using var processed = new MemoryStream(bytes);
                    file = DicomFile.Open(processed, FileReadOption.ReadAll);
                }

                if (compressionType.HasValue && file.Dataset.Contains(DicomTag.PixelData))
                {
                    await using var input = new MemoryStream(bytes);
                    var result = await _processing.CompressAsync(
                        input, "stow.dcm", compressionType.Value, cancellationToken);
                    bytes = result.Content;
                    await using var compressed = new MemoryStream(bytes);
                    file = DicomFile.Open(compressed, FileReadOption.ReadAll);
                }

                await _store.IngestAsync(file, bytes, cancellationToken);

                referenced.Add(new JsonObject
                {
                    ["00081150"] = new JsonObject
                    {
                        ["vr"] = "UI",
                        ["Value"] = new JsonArray(dataset.GetSingleValueOrDefault(DicomTag.SOPClassUID, string.Empty))
                    },
                    ["00081155"] = new JsonObject
                    {
                        ["vr"] = "UI",
                        ["Value"] = new JsonArray(dataset.GetSingleValueOrDefault(DicomTag.SOPInstanceUID, string.Empty))
                    }
                });
            }
            catch (Exception ex) when (ex is DicomProcessingException or DicomFileException or DicomDataException)
            {
                _logger.LogWarning(ex, "STOW-RS rejected an instance.");
                AddFailure(failed, payload, DicomFailureReason.ProcessingFailure);
            }
        }

        var response = new JsonObject
        {
            ["00081199"] = new JsonObject { ["vr"] = "SQ", ["Value"] = referenced },
            ["00081198"] = new JsonObject { ["vr"] = "SQ", ["Value"] = failed }
        };

        if (referenced.Count == 0 && failed.Count > 0)
        {
            return StatusCode(StatusCodes.Status409Conflict,
                Content(response.ToJsonString(), DicomWebResults.DicomJson));
        }

        return Content(response.ToJsonString(), DicomWebResults.DicomJson);
    }

    private async IAsyncEnumerable<DicomPayload> ReadDicomPayloadsAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var contentType = Request.ContentType;
        if (string.IsNullOrWhiteSpace(contentType))
        {
            yield break;
        }

        var mediaType = MediaTypeHeaderValue.Parse(contentType);

        if (!mediaType.MediaType.Value!.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase))
        {
            // Single-part application/dicom request body.
            using var buffer = new MemoryStream();
            await Request.Body.CopyToAsync(buffer, cancellationToken);
            var bytes = buffer.ToArray();
            DicomFile? file = null;
            try
            {
                using var input = new MemoryStream(bytes);
                file = DicomFile.Open(input, FileReadOption.ReadAll);
            }
            catch (DicomFileException)
            {
                yield break;
            }

            yield return new DicomPayload(file, bytes);
            yield break;
        }

        var boundary = HeaderUtilities.RemoveQuotes(mediaType.Boundary).Value;
        if (string.IsNullOrWhiteSpace(boundary))
        {
            yield break;
        }

        var reader = new MultipartReader(boundary, Request.Body);

        while (await reader.ReadNextSectionAsync(cancellationToken) is { } section)
        {
            if (!IsDicomSection(section))
            {
                continue;
            }

            using var buffer = new MemoryStream();
            await section.Body.CopyToAsync(buffer, cancellationToken);
            var bytes = buffer.ToArray();

            DicomFile? file = null;
            try
            {
                using var input = new MemoryStream(bytes);
                file = DicomFile.Open(input, FileReadOption.ReadAll);
            }
            catch (DicomFileException ex)
            {
                _logger.LogWarning(ex, "STOW-RS part is not a readable DICOM file.");
            }

            yield return new DicomPayload(file, bytes);
        }
    }

    private static bool IsDicomSection(MultipartSection section)
    {
        if (ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition) &&
            disposition.IsFileDisposition())
        {
            return true;
        }

        return section.ContentType?.StartsWith("application/dicom", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static void AddFailure(JsonArray failed, DicomPayload payload, DicomFailureReason reason)
    {
        var item = new JsonObject
        {
            ["00081197"] = new JsonObject { ["vr"] = "US", ["Value"] = new JsonArray((int)reason) }
        };

        if (payload.File is not null)
        {
            item["00081150"] = new JsonObject
            {
                ["vr"] = "UI",
                ["Value"] = new JsonArray(payload.File.Dataset.GetSingleValueOrDefault(DicomTag.SOPClassUID, string.Empty))
            };
            item["00081155"] = new JsonObject
            {
                ["vr"] = "UI",
                ["Value"] = new JsonArray(payload.File.Dataset.GetSingleValueOrDefault(DicomTag.SOPInstanceUID, string.Empty))
            };
        }

        failed.Add(item);
    }

    /// <summary>Failure reasons from PS3.18 Table 10.5.1-2.</summary>
    private enum DicomFailureReason
    {
        ProcessingFailure = 0x0110,
        StudyMismatch = 0x0124,
        SeriesMismatch = 0x0128
    }

    private sealed record DicomPayload(DicomFile? File, byte[] Bytes);
}
