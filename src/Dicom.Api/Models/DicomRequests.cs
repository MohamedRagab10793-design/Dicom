using Microsoft.AspNetCore.Mvc;

namespace Dicom.Api.Models;

/// <summary>Multipart form payload for <c>POST /api/dicom/process</c>.</summary>
public sealed class DicomProcessRequest
{
    /// <summary>The DICOM file to process.</summary>
    [FromForm(Name = "file")]
    public IFormFile? File { get; set; }

    /// <summary>Remove patient/PHI/institution information. Defaults to the configured value (true).</summary>
    [FromForm(Name = "anonymize")]
    public bool? Anonymize { get; set; }

    /// <summary>Remove private (odd group) tags. Defaults to the configured value (true).</summary>
    [FromForm(Name = "removePrivateTags")]
    public bool? RemovePrivateTags { get; set; }

    /// <summary>
    /// Target transfer syntax name or UID, for example "JPEG2000Lossless", "RLELossless",
    /// "JPEGLSLossless", "ExplicitVRLittleEndian" (decompress) or "keep".
    /// </summary>
    [FromForm(Name = "transferSyntax")]
    public string? TransferSyntax { get; set; }
}

/// <summary>Multipart form payload for <c>POST /api/dicom/compress</c>.</summary>
public sealed class DicomCompressRequest
{
    /// <summary>The DICOM file to compress.</summary>
    [FromForm(Name = "file")]
    public IFormFile? File { get; set; }

    /// <summary>
    /// Compression to apply to the pixel data. Use one of the
    /// <see cref="DicomCompressionType"/> names (see <c>GET /api/dicom/compression-types</c>).
    /// </summary>
    [FromForm(Name = "compressionType")]
    public DicomCompressionType? CompressionType { get; set; }
}

/// <summary>Multipart form payload for <c>POST /api/dicom/inspect</c>.</summary>
public sealed class DicomInspectRequest
{
    /// <summary>The DICOM file to read.</summary>
    [FromForm(Name = "file")]
    public IFormFile? File { get; set; }
}
