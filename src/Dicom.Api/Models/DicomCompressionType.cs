using System.Text.Json.Serialization;

namespace Dicom.Api.Models;

/// <summary>
/// Pixel-data compression to apply when calling <c>POST /api/dicom/compress</c>.
/// Each value maps to a compressed DICOM transfer syntax.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DicomCompressionType
{
    /// <summary>JPEG 2000 lossless (<c>JPEG2000Lossless</c>). Best compression ratio, no quality loss.</summary>
    Jpeg2000Lossless = 0,

    /// <summary>JPEG 2000 lossy (<c>JPEG2000</c>). High compression ratio with quality loss.</summary>
    Jpeg2000Lossy,

    /// <summary>High-Throughput JPEG 2000 lossless (<c>HTJ2KLossless</c>).</summary>
    Htj2kLossless,

    /// <summary>High-Throughput JPEG 2000 lossless with RPCL (<c>HTJ2KLosslessRPCL</c>).</summary>
    Htj2kLosslessRpcl,

    /// <summary>High-Throughput JPEG 2000 lossy (<c>HTJ2K</c>).</summary>
    Htj2kLossy,

    /// <summary>JPEG-LS lossless (<c>JPEGLSLossless</c>). Fast and well suited to medical images.</summary>
    JpegLsLossless,

    /// <summary>JPEG-LS near-lossless (<c>JPEGLSNearLossless</c>).</summary>
    JpegLsNearLossless,

    /// <summary>JPEG lossless, process 14 (<c>JPEGLossless</c>).</summary>
    JpegLossless,

    /// <summary>JPEG lossless, process 14 SV1 (<c>JPEGLosslessSV1</c>).</summary>
    JpegLosslessSv1,

    /// <summary>JPEG baseline, 8-bit, lossy (<c>JPEGBaseline8Bit</c>). Widely supported.</summary>
    JpegBaseline8Bit,

    /// <summary>JPEG extended, 12-bit, lossy (<c>JPEGExtended12Bit</c>).</summary>
    JpegExtended12Bit,

    /// <summary>RLE lossless (<c>RLELossless</c>). Simple and fast, modest compression.</summary>
    RleLossless
}
