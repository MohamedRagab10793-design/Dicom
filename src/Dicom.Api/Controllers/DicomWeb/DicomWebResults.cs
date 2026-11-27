using Dicom.Api.Models.Store;
using Microsoft.AspNetCore.Mvc;

namespace Dicom.Api.Controllers.DicomWeb;

/// <summary>Shared helpers for the DICOMweb controllers.</summary>
public static class DicomWebResults
{
    public const string DicomJson = "application/dicom+json";

    private static readonly HashSet<string> ReservedParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "limit", "offset", "includefield", "fuzzymatching", "_", "requestType", "anonymize"
    };

    public static DicomWebQuery ParseQuery(IQueryCollection query)
    {
        var limit = DicomWebQuery.DefaultLimit;
        var offset = 0;
        var fuzzy = false;

        if (int.TryParse(query["limit"], out var parsedLimit) && parsedLimit > 0)
        {
            limit = Math.Min(parsedLimit, DicomWebQuery.MaxLimit);
        }

        if (int.TryParse(query["offset"], out var parsedOffset) && parsedOffset > 0)
        {
            offset = parsedOffset;
        }

        if (bool.TryParse(query["fuzzymatching"], out var parsedFuzzy))
        {
            fuzzy = parsedFuzzy;
        }

        var filters = new List<QidoFilter>();
        foreach (var (key, values) in query)
        {
            if (ReservedParameters.Contains(key))
            {
                continue;
            }

            var value = values.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(value))
            {
                filters.Add(new QidoFilter(key, value));
            }
        }

        return new DicomWebQuery
        {
            Limit = limit,
            Offset = offset,
            FuzzyMatching = fuzzy,
            Filters = filters
        };
    }

    public static ContentResult Json(this ControllerBase controller, System.Text.Json.Nodes.JsonNode node)
    {
        return controller.Content(node.ToJsonString(), DicomJson);
    }

    public static void SetPagingHeaders(HttpResponse response, int total, int offset, int limit)
    {
        response.Headers["X-Total-Count"] = total.ToString();
        response.Headers["X-Result-Offset"] = offset.ToString();
        response.Headers["X-Result-Limit"] = limit.ToString();
    }
}
