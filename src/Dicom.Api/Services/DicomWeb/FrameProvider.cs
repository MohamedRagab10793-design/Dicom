using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;

namespace Dicom.Api.Services.DicomWeb;

/// <summary>Extracts individual frames from a DICOM instance, transcoding when a syntax is requested.</summary>
public sealed class FrameProvider
{
    private readonly ITranscoderManager _transcoderManager;
    private readonly ILogger<FrameProvider> _logger;

    public FrameProvider(ITranscoderManager transcoderManager, ILogger<FrameProvider> logger)
    {
        _transcoderManager = transcoderManager;
        _logger = logger;
    }

    /// <summary>
    /// Returns the requested 1-based frames as byte buffers. The dataset is transcoded first when
    /// <paramref name="targetSyntax"/> differs from the stored syntax.
    /// </summary>
    public IReadOnlyList<byte[]> GetFrames(DicomFile file, int[] frameNumbers, DicomTransferSyntax? targetSyntax)
    {
        var dataset = file.Dataset;

        if (!dataset.Contains(DicomTag.PixelData))
        {
            throw new DicomProcessingException(
                StatusCodes.Status415UnsupportedMediaType,
                "The instance has no pixel data, so frames cannot be retrieved.");
        }

        if (targetSyntax is not null && targetSyntax != dataset.InternalTransferSyntax)
        {
            var sourceSyntax = dataset.InternalTransferSyntax;
            var transcoder = new DicomTranscoder(sourceSyntax, targetSyntax);
            var transcoded = transcoder.Transcode(file);
            file = transcoded;
            dataset = transcoded.Dataset;
            _logger.LogInformation("Frames requested as {Target}, transcoded from {Source}.",
                targetSyntax.UID.Name, sourceSyntax.UID.Name);
        }

        var pixelData = DicomPixelData.Create(dataset);
        var frames = new List<byte[]>(frameNumbers.Length);

        foreach (var number in frameNumbers)
        {
            var index = number - 1;
            if (pixelData.NumberOfFrames > 0 && index >= pixelData.NumberOfFrames)
            {
                throw new DicomProcessingException(
                    StatusCodes.Status416RangeNotSatisfiable,
                    $"Frame {number} does not exist; the instance has {pixelData.NumberOfFrames} frame(s).");
            }

            frames.Add(pixelData.GetFrame(index).Data);
        }

        return frames;
    }

    /// <summary>Parses "1", "1,3,5" and "1-3" frame lists into 1-based frame numbers.</summary>
    public static int[] ParseFrameList(string value)
    {
        var frames = new SortedSet<int>();

        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var range = part.Split('-', 2);
            if (range.Length == 2 &&
                int.TryParse(range[0], out var from) &&
                int.TryParse(range[1], out var to) &&
                from > 0 && to >= from)
            {
                if (to - from > 4096)
                {
                    throw new DicomProcessingException(
                        StatusCodes.Status400BadRequest,
                        "Frame range is too large.");
                }

                for (var i = from; i <= to; i++)
                {
                    frames.Add(i);
                }
            }
            else if (int.TryParse(part, out var frame) && frame > 0)
            {
                frames.Add(frame);
            }
            else
            {
                throw new DicomProcessingException(
                    StatusCodes.Status400BadRequest,
                    $"'{value}' is not a valid frame list.");
            }
        }

        if (frames.Count == 0)
        {
            throw new DicomProcessingException(StatusCodes.Status400BadRequest, "No frames were requested.");
        }

        return frames.ToArray();
    }
}
