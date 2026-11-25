using Dicom.Api.Models;
using Dicom.Api.Options;
using Dicom.Api.Services;
using FellowOakDicom.Imaging.Codec;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Dicom.Api.Controllers;

/// <summary>
/// Reads DICOM files, optionally anonymizes them, compresses the pixel data and returns a new .dcm file.
/// </summary>
[ApiController]
[Route("api/dicom")]
public sealed class DicomController : ControllerBase
{
    private const long Megabyte = 1024L * 1024L;

    private readonly IDicomProcessingService _dicomService;
    private readonly ITranscoderManager _transcoderManager;
    private readonly DicomOptions _options;

    public DicomController(
        IDicomProcessingService dicomService,
        ITranscoderManager transcoderManager,
        IOptions<DicomOptions> options)
    {
        _dicomService = dicomService;
        _transcoderManager = transcoderManager;
        _options = options.Value;
    }

    /// <summary>
    /// Uploads a .dcm file, reads it with fo-dicom, optionally removes patient/PHI information,
    /// optionally transcodes (compresses) the pixel data, and returns the saved .dcm file.
    /// </summary>
    /// <param name="request">Multipart form containing the file and processing options.</param>
    /// <param name="cancellationToken">Request cancellation token.</param>
    [HttpPost("process")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(512L * Megabyte)]
    [RequestFormLimits(MultipartBodyLengthLimit = 512L * Megabyte)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Process(
        [FromForm] DicomProcessRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var upload = await ReadUploadAsync(request.File, cancellationToken);

        var result = await _dicomService.ProcessAsync(
            upload,
            request.File!.FileName,
            request.Anonymize ?? _options.AnonymizeByDefault,
            request.RemovePrivateTags ?? _options.RemovePrivateTagsByDefault,
            request.TransferSyntax,
            cancellationToken);

        ApplyResultHeaders(result);
        return File(result.Content, "application/dicom", result.FileName);
    }

    /// <summary>
    /// Uploads a .dcm file and compresses its pixel data using the requested compression type.
    /// The rest of the dataset is left untouched.
    /// </summary>
    /// <param name="request">Multipart form containing the file and the chosen compression type.</param>
    /// <param name="cancellationToken">Request cancellation token.</param>
    [HttpPost("compress")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(512L * Megabyte)]
    [RequestFormLimits(MultipartBodyLengthLimit = 512L * Megabyte)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Compress(
        [FromForm] DicomCompressRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var upload = await ReadUploadAsync(request.File, cancellationToken);

        if (request.CompressionType is null)
        {
            throw new DicomProcessingException(
                StatusCodes.Status400BadRequest,
                $"The 'compressionType' form field is required. Supported values: {string.Join(", ", Enum.GetNames<DicomCompressionType>())}.");
        }

        var result = await _dicomService.CompressAsync(
            upload,
            request.File!.FileName,
            request.CompressionType.Value,
            cancellationToken);

        ApplyResultHeaders(result);
        return File(result.Content, "application/dicom", result.FileName);
    }

    /// <summary>
    /// Reads a .dcm file and returns a summary of its metadata without modifying it.
    /// </summary>
    /// <param name="request">Multipart form containing the file.</param>
    /// <param name="cancellationToken">Request cancellation token.</param>
    [HttpPost("inspect")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(512L * Megabyte)]
    [RequestFormLimits(MultipartBodyLengthLimit = 512L * Megabyte)]
    [ProducesResponseType(typeof(DicomMetadata), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<DicomMetadata>> Inspect(
        [FromForm] DicomInspectRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var upload = await ReadUploadAsync(request.File, cancellationToken);
        var metadata = await _dicomService.InspectAsync(upload, request.File!.FileName, cancellationToken);
        return Ok(metadata);
    }

    /// <summary>
    /// Lists the transfer syntaxes that can be requested from the process endpoint.
    /// </summary>
    [HttpGet("transfer-syntaxes")]
    [ProducesResponseType(typeof(IReadOnlyList<TransferSyntaxOption>), StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<TransferSyntaxOption>> GetTransferSyntaxes() =>
        Ok(DicomTransferSyntaxes.All(_transcoderManager));

    /// <summary>
    /// Lists the compression types accepted by the compress endpoint, with their lossy flag and codec availability.
    /// </summary>
    [HttpGet("compression-types")]
    [ProducesResponseType(typeof(IReadOnlyList<CompressionTypeOption>), StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<CompressionTypeOption>> GetCompressionTypes() =>
        Ok(DicomTransferSyntaxes.AllCompressionTypes(_transcoderManager));

    private void ApplyResultHeaders(DicomProcessResult result)
    {
        Response.Headers["X-Dicom-Original-Transfer-Syntax"] = result.OriginalTransferSyntax;
        Response.Headers["X-Dicom-Output-Transfer-Syntax"] = result.OutputTransferSyntax;
        Response.Headers["X-Dicom-Anonymized"] = result.Anonymized.ToString();
        Response.Headers["X-Dicom-Private-Tags-Removed"] = result.PrivateTagsRemoved.ToString();
        Response.Headers["X-Dicom-Compression-Applied"] = result.CompressionApplied.ToString();
        Response.Headers["X-Dicom-Original-Size"] = result.OriginalSizeBytes.ToString();
        Response.Headers["X-Dicom-Output-Size"] = result.OutputSizeBytes.ToString();

        if (!string.IsNullOrWhiteSpace(result.SopInstanceUid))
        {
            Response.Headers["X-Dicom-Sop-Instance-Uid"] = result.SopInstanceUid;
        }

        if (!string.IsNullOrWhiteSpace(result.StudyInstanceUid))
        {
            Response.Headers["X-Dicom-Study-Instance-Uid"] = result.StudyInstanceUid;
        }
    }

    private async Task<MemoryStream> ReadUploadAsync(IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new DicomProcessingException(StatusCodes.Status400BadRequest, "A non-empty .dcm file must be uploaded in the 'file' form field.");
        }

        if (file.Length > _options.MaxFileSizeBytes)
        {
            throw new DicomProcessingException(
                StatusCodes.Status413PayloadTooLarge,
                $"The uploaded file is {file.Length} bytes, which exceeds the {_options.MaxFileSizeBytes} byte limit.");
        }

        var stream = new MemoryStream(file.Length > int.MaxValue ? 0 : (int)file.Length);
        await file.CopyToAsync(stream, cancellationToken);
        stream.Position = 0;
        return stream;
    }
}
