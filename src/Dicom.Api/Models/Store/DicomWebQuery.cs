namespace Dicom.Api.Models.Store;

/// <summary>One QIDO-RS attribute filter (keyword and raw query value).</summary>
public sealed record QidoFilter(string Attribute, string Value);

/// <summary>
/// Parsed QIDO-RS query string: paging, fuzzy matching and attribute filters.
/// </summary>
public sealed class DicomWebQuery
{
    public const int DefaultLimit = 100;
    public const int MaxLimit = 1000;

    public int Limit { get; init; } = DefaultLimit;
    public int Offset { get; init; }
    public bool FuzzyMatching { get; init; }
    public IReadOnlyList<QidoFilter> Filters { get; init; } = [];

    public bool Has(string attribute) =>
        Filters.Any(f => string.Equals(f.Attribute, attribute, StringComparison.OrdinalIgnoreCase));

    public string? Get(string attribute) =>
        Filters.FirstOrDefault(f => string.Equals(f.Attribute, attribute, StringComparison.OrdinalIgnoreCase))?.Value;
}
