namespace Dicom.Api.Options;

/// <summary>
/// Settings for DICOM processing, bound from the "Dicom" section of appsettings.json.
/// </summary>
public sealed class DicomOptions
{
    public const string SectionName = "Dicom";

    /// <summary>Maximum accepted upload size in bytes.</summary>
    public long MaxFileSizeBytes { get; set; } = 200L * 1024 * 1024;

    /// <summary>Anonymize files when the request does not specify the "anonymize" form field.</summary>
    public bool AnonymizeByDefault { get; set; } = true;

    /// <summary>Remove private tags when the request does not specify the "removePrivateTags" form field.</summary>
    public bool RemovePrivateTagsByDefault { get; set; } = true;

    /// <summary>
    /// Transfer syntax used when the request does not specify "transferSyntax".
    /// Use "keep" (or leave empty) to keep the source syntax, or a name/UID such as
    /// "JPEG2000Lossless" / "1.2.840.10008.1.2.4.90".
    /// </summary>
    public string? DefaultTransferSyntax { get; set; }
}
