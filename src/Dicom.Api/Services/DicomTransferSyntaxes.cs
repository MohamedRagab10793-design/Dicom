using FellowOakDicom;
using FellowOakDicom.Imaging.Codec;

namespace Dicom.Api.Services;

/// <summary>
/// Describes a transfer syntax that callers can request for compression or decompression.
/// </summary>
public sealed record TransferSyntaxOption(
    string Name,
    string Uid,
    string Description,
    bool IsCompressed,
    bool IsLossy,
    bool Available);

/// <summary>
/// Friendly-name lookup for the transfer syntaxes supported by fo-dicom and fo-dicom.Codecs.
/// </summary>
public static class DicomTransferSyntaxes
{
    private static readonly (string Name, string Uid, string Description, bool IsCompressed, bool IsLossy)[] Known =
    [
        ("ExplicitVRLittleEndian", "1.2.840.10008.1.2.1", "Uncompressed, explicit VR little endian", false, false),
        ("ImplicitVRLittleEndian", "1.2.840.10008.1.2", "Uncompressed, implicit VR little endian", false, false),
        ("ExplicitVRBigEndian", "1.2.840.10008.1.2.2", "Uncompressed, explicit VR big endian", false, false),
        ("DeflatedExplicitVRLittleEndian", "1.2.840.10008.1.2.1.99", "Deflate compressed dataset (not pixel data)", true, false),
        ("RLELossless", "1.2.840.10008.1.2.5", "RLE lossless", true, false),
        ("JPEGBaseline8Bit", "1.2.840.10008.1.2.4.50", "JPEG baseline, 8-bit, lossy", true, true),
        ("JPEGExtended12Bit", "1.2.840.10008.1.2.4.51", "JPEG extended, 12-bit, lossy", true, true),
        ("JPEGLossless", "1.2.840.10008.1.2.4.57", "JPEG lossless (process 14)", true, false),
        ("JPEGLosslessSV1", "1.2.840.10008.1.2.4.70", "JPEG lossless (process 14, SV1)", true, false),
        ("JPEGLSLossless", "1.2.840.10008.1.2.4.80", "JPEG-LS lossless", true, false),
        ("JPEGLSNearLossless", "1.2.840.10008.1.2.4.81", "JPEG-LS near-lossless", true, true),
        ("JPEG2000Lossless", "1.2.840.10008.1.2.4.90", "JPEG 2000 lossless", true, false),
        ("JPEG2000", "1.2.840.10008.1.2.4.91", "JPEG 2000 lossy", true, true),
        ("HTJ2KLossless", "1.2.840.10008.1.2.4.201", "High-Throughput JPEG 2000 lossless", true, false),
        ("HTJ2KLosslessRPCL", "1.2.840.10008.1.2.4.202", "High-Throughput JPEG 2000 lossless with RPCL", true, false),
        ("HTJ2K", "1.2.840.10008.1.2.4.203", "High-Throughput JPEG 2000 lossy", true, true)
    ];

    private static readonly Dictionary<string, (string Name, string Uid, string Description, bool IsCompressed, bool IsLossy)> ByName =
        Known.ToDictionary(entry => entry.Name, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, (string Name, string Uid, string Description, bool IsCompressed, bool IsLossy)> ByUid =
        Known.ToDictionary(entry => entry.Uid, StringComparer.Ordinal);

    /// <summary>All well-known options, annotated with whether a codec is currently registered.</summary>
    public static IReadOnlyList<TransferSyntaxOption> All(ITranscoderManager transcoderManager) =>
        Known.Select(entry => new TransferSyntaxOption(
                entry.Name,
                entry.Uid,
                entry.Description,
                entry.IsCompressed,
                entry.IsLossy,
                IsRegistered(entry.Uid, transcoderManager)))
            .ToList();

    /// <summary>
    /// Resolves a friendly name or a transfer syntax UID.
    /// Returns null with no error for "keep"/null/empty, and null with an error for invalid values.
    /// </summary>
    public static DicomTransferSyntax? Resolve(string? value, out string? error)
    {
        error = null;

        if (string.IsNullOrWhiteSpace(value) || value.Equals("keep", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var trimmed = value.Trim();
        var uid = trimmed;

        if (!trimmed.Contains('.') && ByName.TryGetValue(trimmed, out var byName))
        {
            uid = byName.Uid;
        }
        else if (trimmed.Contains('.') && !ByUid.TryGetValue(trimmed, out _))
        {
            // Allow any UID known to fo-dicom (e.g. newer syntaxes not listed above).
            if (!DicomUID.IsValidUid(trimmed))
            {
                error = $"'{trimmed}' is not a valid transfer syntax name or UID.";
                return null;
            }
        }

        if (!DicomUID.IsValidUid(uid))
        {
            error = $"'{trimmed}' is not a valid transfer syntax name or UID.";
            return null;
        }

        var resolved = DicomTransferSyntax.Lookup(DicomUID.Parse(uid));
        if (resolved is null)
        {
            error = $"Transfer syntax '{trimmed}' ({uid}) is not known to fo-dicom.";
            return null;
        }

        return resolved;
    }

    private static bool IsRegistered(string uid, ITranscoderManager transcoderManager)
    {
        var syntax = DicomTransferSyntax.Lookup(DicomUID.Parse(uid));
        return syntax is not null && (syntax.IsEncapsulated == false || transcoderManager.HasCodec(syntax));
    }

    /// <summary>Checks whether the registered codecs can convert between the two syntaxes.</summary>
    public static bool CanTranscode(
        DicomTransferSyntax from,
        DicomTransferSyntax to,
        ITranscoderManager transcoderManager) =>
        from == to || transcoderManager.CanTranscode(from, to);
}
