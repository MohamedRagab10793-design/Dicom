using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Dicom.Api.Models.Store;
using Dicom.Api.Services.DicomWeb;
using Dicom.Api.Services.Store;
using FellowOakDicom;
using FellowOakDicom.Imaging.Codec;
using Dicom.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Dicom.Api.Controllers.DicomWeb;

/// <summary>WADO-RS retrieval endpoints (PS3.18 10.4): DICOM, metadata, frames, rendered, thumbnail.</summary>
[ApiController]
[Route("dicomweb")]
public sealed partial class WadoController : ControllerBase
{
    private readonly IDicomStore _store;
    private readonly FrameProvider _frames;
    private readonly RenderedImageProvider _renderer;

    public WadoController(IDicomStore store, FrameProvider frames, RenderedImageProvider renderer)
    {
        _store = store;
        _frames = frames;
        _renderer = renderer;
    }

    // ---------------------------------------------------------------- retrieval

    [HttpGet("studies/{studyInstanceUid}")]
    public async Task<IActionResult> RetrieveStudy(string studyInstanceUid, CancellationToken cancellationToken)
    {
        if (WantsJson())
        {
            var study = await _store.GetStudyAsync(studyInstanceUid, cancellationToken);
            return study is null
                ? NotFound()
                : this.Json(DicomJsonWriter.WriteDatasets([DicomWebJson.ToDataset(study)]));
        }

        var studyRecord = await _store.GetStudyAsync(studyInstanceUid, cancellationToken);
        if (studyRecord is null)
        {
            return NotFound();
        }

        var instances = await _store.GetStudyInstancesAsync(studyInstanceUid, cancellationToken);
        return await WriteDicomMultipartAsync(instances, cancellationToken);
    }

    [HttpGet("studies/{studyInstanceUid}/series/{seriesInstanceUid}")]
    public async Task<IActionResult> RetrieveSeries(
        string studyInstanceUid,
        string seriesInstanceUid,
        CancellationToken cancellationToken)
    {
        if (WantsJson())
        {
            var series = await _store.GetSeriesAsync(studyInstanceUid, seriesInstanceUid, cancellationToken);
            return series is null
                ? NotFound()
                : this.Json(DicomJsonWriter.WriteDatasets([DicomWebJson.ToDataset(series)]));
        }

        var instances = await _store.GetSeriesInstancesAsync(studyInstanceUid, seriesInstanceUid, cancellationToken);
        if (instances.Count == 0)
        {
            return NotFound();
        }

        return await WriteDicomMultipartAsync(instances, cancellationToken);
    }

    [HttpGet("studies/{studyInstanceUid}/series/{seriesInstanceUid}/instances/{sopInstanceUid}")]
    public async Task<IActionResult> RetrieveInstance(
        string studyInstanceUid,
        string seriesInstanceUid,
        string sopInstanceUid,
        CancellationToken cancellationToken)
    {
        var instance = await _store.GetInstanceAsync(studyInstanceUid, seriesInstanceUid, sopInstanceUid, cancellationToken);
        if (instance is null)
        {
            return NotFound();
        }

        if (WantsJson())
        {
            return this.Json(DicomJsonWriter.WriteDatasets([DicomWebJson.ToDataset(instance)]));
        }

        var bytes = await ReadInstanceBytesAsync(instance, cancellationToken);
        var writer = new MultipartWriter(CreateBoundary());
        Response.ContentType = writer.ContentType("application/dicom");
        await writer.WritePartAsync(Response.Body, "application/dicom", bytes, cancellationToken);
        await writer.WriteEndAsync(Response.Body, cancellationToken);
        return new EmptyResult();
    }

    // ----------------------------------------------------------------- metadata

    [HttpGet("studies/{studyInstanceUid}/metadata")]
    public async Task<IActionResult> StudyMetadata(string studyInstanceUid, CancellationToken cancellationToken)
    {
        if (await _store.GetStudyAsync(studyInstanceUid, cancellationToken) is null)
        {
            return NotFound();
        }

        var instances = await _store.GetStudyInstancesAsync(studyInstanceUid, cancellationToken);
        var json = new JsonArray();
        foreach (var instance in instances)
        {
            json.Add(await BuildMetadataAsync(instance, cancellationToken));
        }

        return this.Json(json);
    }

    [HttpGet("studies/{studyInstanceUid}/series/{seriesInstanceUid}/metadata")]
    public async Task<IActionResult> SeriesMetadata(
        string studyInstanceUid,
        string seriesInstanceUid,
        CancellationToken cancellationToken)
    {
        var instances = await _store.GetSeriesInstancesAsync(studyInstanceUid, seriesInstanceUid, cancellationToken);
        if (instances.Count == 0)
        {
            return NotFound();
        }

        var json = new JsonArray();
        foreach (var instance in instances)
        {
            json.Add(await BuildMetadataAsync(instance, cancellationToken));
        }

        return this.Json(json);
    }

    [HttpGet("studies/{studyInstanceUid}/series/{seriesInstanceUid}/instances/{sopInstanceUid}/metadata")]
    public async Task<IActionResult> InstanceMetadata(
        string studyInstanceUid,
        string seriesInstanceUid,
        string sopInstanceUid,
        CancellationToken cancellationToken)
    {
        var instance = await _store.GetInstanceAsync(studyInstanceUid, seriesInstanceUid, sopInstanceUid, cancellationToken);
        if (instance is null)
        {
            return NotFound();
        }

        return this.Json(await BuildMetadataAsync(instance, cancellationToken));
    }

    // ------------------------------------------------------------------- frames

    [HttpGet("studies/{studyInstanceUid}/series/{seriesInstanceUid}/instances/{sopInstanceUid}/frames/{frames}")]
    public async Task<IActionResult> RetrieveFrames(
        string studyInstanceUid,
        string seriesInstanceUid,
        string sopInstanceUid,
        string frames,
        CancellationToken cancellationToken)
    {
        var instance = await _store.GetInstanceAsync(studyInstanceUid, seriesInstanceUid, sopInstanceUid, cancellationToken);
        if (instance is null)
        {
            return NotFound();
        }

        var numbers = FrameProvider.ParseFrameList(frames);
        var targetSyntax = ResolveRequestedTransferSyntax();
        var file = await _store.OpenAsync(instance, cancellationToken);
        var datas = _frames.GetFrames(file, numbers, targetSyntax);

        var wantsMultipart = numbers.Length > 1 || AcceptsMultipart();
        if (!wantsMultipart)
        {
            Response.ContentType = "application/octet-stream";
            await Response.Body.WriteAsync(datas[0], cancellationToken);
            return new EmptyResult();
        }

        var writer = new MultipartWriter(CreateBoundary());
        Response.ContentType = writer.ContentType("application/octet-stream");
        foreach (var data in datas)
        {
            await writer.WritePartAsync(Response.Body, "application/octet-stream", data, cancellationToken);
        }

        await writer.WriteEndAsync(Response.Body, cancellationToken);
        return new EmptyResult();
    }

    // ----------------------------------------------------------------- rendered

    [HttpGet("studies/{studyInstanceUid}/series/{seriesInstanceUid}/instances/{sopInstanceUid}/rendered")]
    public Task<IActionResult> Rendered(
        string studyInstanceUid,
        string seriesInstanceUid,
        string sopInstanceUid,
        CancellationToken cancellationToken) =>
        RenderAsync(studyInstanceUid, seriesInstanceUid, sopInstanceUid, thumbnail: false, cancellationToken);

    [HttpGet("studies/{studyInstanceUid}/series/{seriesInstanceUid}/instances/{sopInstanceUid}/thumbnail")]
    public Task<IActionResult> Thumbnail(
        string studyInstanceUid,
        string seriesInstanceUid,
        string sopInstanceUid,
        CancellationToken cancellationToken) =>
        RenderAsync(studyInstanceUid, seriesInstanceUid, sopInstanceUid, thumbnail: true, cancellationToken);

    private async Task<IActionResult> RenderAsync(
        string studyInstanceUid,
        string seriesInstanceUid,
        string sopInstanceUid,
        bool thumbnail,
        CancellationToken cancellationToken)
    {
        var instance = await _store.GetInstanceAsync(studyInstanceUid, seriesInstanceUid, sopInstanceUid, cancellationToken);
        if (instance is null)
        {
            return NotFound();
        }

        var (center, width) = ParseWindow(Request.Query["window"].FirstOrDefault());
        var maxSize = thumbnail ? 160 : ParseViewport(Request.Query["viewport"].FirstOrDefault());
        var quality = int.TryParse(Request.Query["quality"], out var parsedQuality) ? parsedQuality : 85;
        var frame = int.TryParse(Request.Query["frame"], out var parsedFrame) ? Math.Max(1, parsedFrame) : 1;

        var file = await _store.OpenAsync(instance, cancellationToken);
        var jpeg = _renderer.Render(file, frame, center, width, maxSize, quality);

        Response.Headers.CacheControl = "public, max-age=600";
        return File(jpeg, "image/jpeg");
    }

    // ------------------------------------------------------------------ helpers

    private async Task<JsonObject> BuildMetadataAsync(InstanceRecord instance, CancellationToken cancellationToken)
    {
        var file = await _store.OpenAsync(instance, cancellationToken);
        var json = DicomJsonWriter.WriteDataset(file.Dataset, _ => FrameBulkDataUri(instance));
        json["00020010"] = new JsonObject
        {
            ["vr"] = "UI",
            ["Value"] = new JsonArray(file.Dataset.InternalTransferSyntax.UID.UID)
        };

        return json;
    }

    private string FrameBulkDataUri(InstanceRecord instance) =>
        $"{Request.Scheme}://{Request.Host}{Request.PathBase}/dicomweb/studies/{instance.StudyInstanceUid}" +
        $"/series/{instance.SeriesInstanceUid}/instances/{instance.SopInstanceUid}/frames/1";

    private async Task<IActionResult> WriteDicomMultipartAsync(
        IReadOnlyList<InstanceRecord> instances,
        CancellationToken cancellationToken)
    {
        if (instances.Count == 0)
        {
            return NotFound();
        }

        var writer = new MultipartWriter(CreateBoundary());
        Response.ContentType = writer.ContentType("application/dicom");

        foreach (var instance in instances)
        {
            var bytes = await ReadInstanceBytesAsync(instance, cancellationToken);
            await writer.WritePartAsync(Response.Body, "application/dicom", bytes, cancellationToken);
        }

        await writer.WriteEndAsync(Response.Body, cancellationToken);
        return new EmptyResult();
    }

    private async Task<byte[]> ReadInstanceBytesAsync(InstanceRecord instance, CancellationToken cancellationToken)
    {
        var bytes = await _store.ReadBytesAsync(instance, cancellationToken);
        var target = ResolveRequestedTransferSyntax();
        if (target is null)
        {
            return bytes;
        }

        using var input = new MemoryStream(bytes);
        var file = DicomFile.Open(input, FileReadOption.ReadAll);
        if (file.Dataset.InternalTransferSyntax == target || !file.Dataset.Contains(DicomTag.PixelData))
        {
            return bytes;
        }

        var transcoded = new DicomTranscoder(file.Dataset.InternalTransferSyntax, target).Transcode(file);
        using var output = new MemoryStream();
        transcoded.Save(output);
        return output.ToArray();
    }

    private DicomTransferSyntax? ResolveRequestedTransferSyntax()
    {
        var accept = Request.Headers.Accept.ToString();
        var match = TransferSyntaxRegex().Match(accept);
        if (!match.Success)
        {
            return null;
        }

        var value = match.Groups[1].Value;
        if (value is "*" or "")
        {
            return null;
        }

        var syntax = DicomTransferSyntax.Lookup(DicomUID.Parse(value));
        if (syntax is null)
        {
            throw new DicomProcessingException(
                StatusCodes.Status406NotAcceptable,
                $"Transfer syntax '{value}' is not supported.");
        }

        return syntax;
    }

    private bool WantsJson()
    {
        var accept = Request.Headers.Accept.ToString();
        return accept.Contains("application/dicom+json", StringComparison.OrdinalIgnoreCase) &&
               !accept.Contains("multipart/related", StringComparison.OrdinalIgnoreCase);
    }

    private bool AcceptsMultipart() =>
        Request.Headers.Accept.ToString().Contains("multipart/related", StringComparison.OrdinalIgnoreCase);

    private static string CreateBoundary() => $"dicomweb-{Guid.NewGuid():N}";

    private static (double? Center, double? Width) ParseWindow(string? window)
    {
        if (string.IsNullOrWhiteSpace(window))
        {
            return (null, null);
        }

        var parts = window.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 ||
            !double.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var center) ||
            !double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var width))
        {
            return (null, null);
        }

        return (center, width);
    }

    private static int ParseViewport(string? viewport)
    {
        if (string.IsNullOrWhiteSpace(viewport))
        {
            return 0;
        }

        var parts = viewport.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 && int.TryParse(parts[0], out var width) ? Math.Clamp(width, 16, 4096) : 0;
    }

    [GeneratedRegex(@"transfer-syntax\s*=\s*""?([0-9.*]+)""?", RegexOptions.IgnoreCase)]
    private static partial Regex TransferSyntaxRegex();
}
