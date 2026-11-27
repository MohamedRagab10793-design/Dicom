using Dicom.Api.Models.Store;
using Dicom.Api.Services.DicomWeb;
using Dicom.Api.Services.Store;
using FellowOakDicom;
using Microsoft.AspNetCore.Mvc;

namespace Dicom.Api.Controllers.DicomWeb;

/// <summary>QIDO-RS search endpoints (PS3.18 10.6).</summary>
[ApiController]
[Route("dicomweb")]
[Produces(DicomWebResults.DicomJson)]
public sealed class QidoController : ControllerBase
{
    private readonly IDicomStore _store;

    public QidoController(IDicomStore store)
    {
        _store = store;
    }

    [HttpGet("studies")]
    public async Task<IActionResult> SearchStudies(CancellationToken cancellationToken)
    {
        var query = DicomWebResults.ParseQuery(Request.Query);
        var result = await _store.QueryStudiesAsync(query, cancellationToken);
        DicomWebResults.SetPagingHeaders(Response, result.Total, result.Offset, result.Limit);
        return this.Json(ToJson(result.Items.Select(DicomWebJson.ToDataset)));
    }

    [HttpGet("studies/{studyInstanceUid}/series")]
    public async Task<IActionResult> SearchSeries(string studyInstanceUid, CancellationToken cancellationToken)
    {
        if (await _store.GetStudyAsync(studyInstanceUid, cancellationToken) is null)
        {
            return NotFound();
        }

        var query = DicomWebResults.ParseQuery(Request.Query);
        var result = await _store.QuerySeriesAsync(studyInstanceUid, query, cancellationToken);
        DicomWebResults.SetPagingHeaders(Response, result.Total, result.Offset, result.Limit);
        return this.Json(ToJson(result.Items.Select(DicomWebJson.ToDataset)));
    }

    [HttpGet("studies/{studyInstanceUid}/series/{seriesInstanceUid}/instances")]
    public async Task<IActionResult> SearchInstances(
        string studyInstanceUid,
        string seriesInstanceUid,
        CancellationToken cancellationToken)
    {
        if (await _store.GetSeriesAsync(studyInstanceUid, seriesInstanceUid, cancellationToken) is null)
        {
            return NotFound();
        }

        var query = DicomWebResults.ParseQuery(Request.Query);
        var result = await _store.QueryInstancesAsync(studyInstanceUid, seriesInstanceUid, query, cancellationToken);
        DicomWebResults.SetPagingHeaders(Response, result.Total, result.Offset, result.Limit);
        return this.Json(ToJson(result.Items.Select(DicomWebJson.ToDataset)));
    }

    [HttpGet("studies/{studyInstanceUid}/instances")]
    public async Task<IActionResult> SearchStudyInstances(string studyInstanceUid, CancellationToken cancellationToken)
    {
        if (await _store.GetStudyAsync(studyInstanceUid, cancellationToken) is null)
        {
            return NotFound();
        }

        var query = DicomWebResults.ParseQuery(Request.Query);
        var result = await _store.QueryInstancesAsync(studyInstanceUid, null, query, cancellationToken);
        DicomWebResults.SetPagingHeaders(Response, result.Total, result.Offset, result.Limit);
        return this.Json(ToJson(result.Items.Select(DicomWebJson.ToDataset)));
    }

    [HttpGet("instances")]
    public async Task<IActionResult> SearchAllInstances(CancellationToken cancellationToken)
    {
        var query = DicomWebResults.ParseQuery(Request.Query);
        var result = await _store.QueryInstancesAsync(null, null, query, cancellationToken);
        DicomWebResults.SetPagingHeaders(Response, result.Total, result.Offset, result.Limit);
        return this.Json(ToJson(result.Items.Select(DicomWebJson.ToDataset)));
    }

    private static System.Text.Json.Nodes.JsonArray ToJson(IEnumerable<DicomDataset> datasets) =>
        DicomJsonWriter.WriteDatasets(datasets);
}
