using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;
using SkiaSharp;

namespace Dicom.Api.Services.DicomWeb;

/// <summary>Renders a windowed JPEG preview of a single frame for /rendered and /thumbnail.</summary>
public sealed class RenderedImageProvider
{
    public byte[] Render(
        DicomFile file,
        int frameNumber,
        double? windowCenter,
        double? windowWidth,
        int maxSize,
        int quality)
    {
        var dataset = file.Dataset;

        if (!dataset.Contains(DicomTag.PixelData))
        {
            throw new DicomProcessingException(
                StatusCodes.Status415UnsupportedMediaType,
                "The instance has no pixel data to render.");
        }

        if (dataset.InternalTransferSyntax.IsEncapsulated)
        {
            var transcoder = new DicomTranscoder(dataset.InternalTransferSyntax, DicomTransferSyntax.ExplicitVRLittleEndian);
            file = transcoder.Transcode(file);
            dataset = file.Dataset;
        }

        var pixelData = DicomPixelData.Create(dataset);
        var index = frameNumber - 1;
        if (index < 0 || index >= Math.Max(1, pixelData.NumberOfFrames))
        {
            throw new DicomProcessingException(
                StatusCodes.Status416RangeNotSatisfiable,
                $"Frame {frameNumber} does not exist; the instance has {pixelData.NumberOfFrames} frame(s).");
        }

        var rows = dataset.GetSingleValueOrDefault(DicomTag.Rows, 0);
        var columns = dataset.GetSingleValueOrDefault(DicomTag.Columns, 0);
        var samples = dataset.GetSingleValueOrDefault(DicomTag.SamplesPerPixel, 1);
        var bitsAllocated = dataset.GetSingleValueOrDefault(DicomTag.BitsAllocated, 8);
        var photometric = dataset.GetSingleValueOrDefault(DicomTag.PhotometricInterpretation, "MONOCHROME2");
        var planar = dataset.GetSingleValueOrDefault(DicomTag.PlanarConfiguration, 0);
        var pixelRepresentation = dataset.GetSingleValueOrDefault(DicomTag.PixelRepresentation, 0);
        var rescaleSlope = dataset.GetSingleValueOrDefault(DicomTag.RescaleSlope, 1.0);
        var rescaleIntercept = dataset.GetSingleValueOrDefault(DicomTag.RescaleIntercept, 0.0);
        windowCenter ??= dataset.TryGetSingleValue<double>(DicomTag.WindowCenter, out var dsCenter) ? dsCenter : null;
        windowWidth ??= dataset.TryGetSingleValue<double>(DicomTag.WindowWidth, out var dsWidth) ? dsWidth : null;

        if (rows <= 0 || columns <= 0)
        {
            throw new DicomProcessingException(
                StatusCodes.Status415UnsupportedMediaType,
                "The instance does not describe image dimensions.");
        }

        var frame = pixelData.GetFrame(index).Data;
        using var bitmap = BuildBitmap(frame, rows, columns, samples, bitsAllocated, photometric, planar,
            pixelRepresentation, rescaleSlope, rescaleIntercept, windowCenter, windowWidth);

        using var resized = Resize(bitmap, maxSize);

        using var image = SKImage.FromBitmap(resized);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, Math.Clamp(quality, 10, 100));
        return data.ToArray();
    }

    private static SKBitmap BuildBitmap(
        byte[] frame,
        int rows,
        int columns,
        int samples,
        int bitsAllocated,
        string photometric,
        int planar,
        int pixelRepresentation,
        double rescaleSlope,
        double rescaleIntercept,
        double? windowCenter,
        double? windowWidth)
    {
        var bitmap = new SKBitmap(new SKImageInfo(columns, rows, SKColorType.Rgba8888, SKAlphaType.Opaque));
        var upper = photometric.ToUpperInvariant();

        if (samples == 1 && upper is "MONOCHROME1" or "MONOCHROME2")
        {
            var pixels = ReadGrayValues(frame, columns * rows, bitsAllocated, pixelRepresentation, rescaleSlope, rescaleIntercept);
            var (center, width) = ResolveWindow(pixels, windowCenter, windowWidth);
            var invert = upper == "MONOCHROME1";
            var low = center - (width / 2.0);

            for (var y = 0; y < rows; y++)
            {
                var offset = y * columns;
                for (var x = 0; x < columns; x++)
                {
                    var normalized = (pixels[offset + x] - low) / width;
                    var value = (byte)Math.Clamp(normalized * 255.0, 0, 255);
                    if (invert)
                    {
                        value = (byte)(255 - value);
                    }

                    bitmap.SetPixel(x, y, new SKColor(value, value, value));
                }
            }

            return bitmap;
        }

        if (samples == 3 && bitsAllocated == 8)
        {
            var ybr = upper.StartsWith("YBR", StringComparison.Ordinal);
            var pixelCount = columns * rows;

            for (var y = 0; y < rows; y++)
            {
                for (var x = 0; x < columns; x++)
                {
                    int r, g, b;
                    if (planar == 0)
                    {
                        var i = (y * columns + x) * 3;
                        r = frame[i];
                        g = frame[i + 1];
                        b = frame[i + 2];
                    }
                    else
                    {
                        var i = y * columns + x;
                        r = frame[i];
                        g = frame[pixelCount + i];
                        b = frame[pixelCount * 2 + i];
                    }

                    if (ybr)
                    {
                        (r, g, b) = YbrToRgb(r, g, b);
                    }

                    bitmap.SetPixel(x, y, new SKColor((byte)r, (byte)g, (byte)b));
                }
            }

            return bitmap;
        }

        bitmap.Dispose();
        throw new DicomProcessingException(
            StatusCodes.Status415UnsupportedMediaType,
            $"Rendered previews are not supported for photometric interpretation '{photometric}' " +
            $"with {samples} sample(s) and {bitsAllocated} bits allocated.");
    }

    private static SKBitmap Resize(SKBitmap bitmap, int maxSize)
    {
        if (maxSize <= 0 || (bitmap.Width <= maxSize && bitmap.Height <= maxSize))
        {
            return bitmap.Copy();
        }

        var ratio = Math.Min((double)maxSize / bitmap.Width, (double)maxSize / bitmap.Height);
        var width = Math.Max(1, (int)Math.Round(bitmap.Width * ratio));
        var height = Math.Max(1, (int)Math.Round(bitmap.Height * ratio));

        return bitmap.Resize(
            new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None)) ?? bitmap.Copy();
    }

    private static double[] ReadGrayValues(
        byte[] frame,
        int count,
        int bitsAllocated,
        int pixelRepresentation,
        double rescaleSlope,
        double rescaleIntercept)
    {
        var values = bitsAllocated switch
        {
            8 => frame.Take(count).Select(b => (double)b).ToArray(),
            16 => Read16Bit(frame, count, pixelRepresentation == 1),
            _ => throw new DicomProcessingException(
                StatusCodes.Status415UnsupportedMediaType,
                $"Rendered previews support 8- and 16-bit grayscale, not {bitsAllocated}-bit.")
        };

        if (rescaleSlope != 1.0 || rescaleIntercept != 0.0)
        {
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = values[i] * rescaleSlope + rescaleIntercept;
            }
        }

        return values;
    }

    private static double[] Read16Bit(byte[] frame, int count, bool signed)
    {
        var values = new double[count];
        for (var i = 0; i < count; i++)
        {
            values[i] = signed
                ? BitConverter.ToInt16(frame, i * 2)
                : BitConverter.ToUInt16(frame, i * 2);
        }

        return values;
    }

    private static (double Center, double Width) ResolveWindow(double[] pixels, double? center, double? width)
    {
        if (center.HasValue && width is > 0)
        {
            return (center.Value, width.Value);
        }

        var min = double.MaxValue;
        var max = double.MinValue;
        foreach (var value in pixels)
        {
            if (value < min) min = value;
            if (value > max) max = value;
        }

        if (max <= min)
        {
            max = min + 1;
        }

        return ((min + max) / 2.0, max - min);
    }

    private static (int R, int G, int B) YbrToRgb(int y, int cb, int cr)
    {
        var r = y + 1.402 * (cr - 128);
        var g = y - 0.344136 * (cb - 128) - 0.714136 * (cr - 128);
        var b = y + 1.772 * (cb - 128);
        return ((int)Math.Clamp(r, 0, 255), (int)Math.Clamp(g, 0, 255), (int)Math.Clamp(b, 0, 255));
    }
}
