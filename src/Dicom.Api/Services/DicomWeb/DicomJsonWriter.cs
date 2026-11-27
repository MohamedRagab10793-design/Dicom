using System.Globalization;
using System.Text.Json.Nodes;
using FellowOakDicom;

namespace Dicom.Api.Services.DicomWeb;

/// <summary>Minimal DICOM JSON (PS3.18 F) writer used by QIDO-RS and WADO-RS metadata.</summary>
public static class DicomJsonWriter
{
    private static readonly HashSet<DicomVR> BinaryVrs =
    [
        DicomVR.OB, DicomVR.OW, DicomVR.OF, DicomVR.OD, DicomVR.OL, DicomVR.OV, DicomVR.UN, DicomVR.AT
    ];

    public static JsonArray WriteDatasets(
        IEnumerable<DicomDataset> datasets,
        Func<DicomTag, string>? bulkDataUri = null)
    {
        var array = new JsonArray();
        foreach (var dataset in datasets)
        {
            array.Add(WriteDataset(dataset, bulkDataUri));
        }

        return array;
    }

    public static JsonObject WriteDataset(DicomDataset dataset, Func<DicomTag, string>? bulkDataUri = null)
    {
        var json = new JsonObject();

        foreach (var item in dataset)
        {
            if (item is DicomSequence sequence)
            {
                json[TagKey(sequence.Tag)] = new JsonObject
                {
                    ["vr"] = "SQ",
                    ["Value"] = new JsonArray(sequence.Items
                        .Select(child => (JsonNode)WriteDataset(child, bulkDataUri))
                        .ToArray())
                };
                continue;
            }

            if (item is not DicomElement element)
            {
                continue;
            }

            if (IsBulkTag(element.Tag) && bulkDataUri is not null)
            {
                json[TagKey(element.Tag)] = new JsonObject
                {
                    ["vr"] = VrOf(element.Tag).Code,
                    ["BulkDataURI"] = bulkDataUri(element.Tag)
                };
                continue;
            }

            json[TagKey(element.Tag)] = WriteElementValue(dataset, element);
        }

        return json;
    }

    private static JsonObject WriteElementValue(DicomDataset dataset, DicomElement element)
    {
        var vr = element.ValueRepresentation;

        if (BinaryVrs.Contains(vr))
        {
            byte[]? bytes = element.Buffer?.Data;
            return new JsonObject
            {
                ["vr"] = vr.Code,
                ["InlineBinary"] = bytes is { Length: > 0 } ? Convert.ToBase64String(bytes) : string.Empty
            };
        }

        var values = new JsonArray();

        if (vr == DicomVR.PN)
        {
            foreach (var name in dataset.GetValues<string>(element.Tag))
            {
                var trimmed = name?.TrimEnd('\0', ' ');
                if (!string.IsNullOrEmpty(trimmed))
                {
                    values.Add(new JsonObject { ["Alphabetic"] = trimmed });
                }
            }
        }
        else if (IsIntegerVr(vr))
        {
            if (vr == DicomVR.US)
            {
                foreach (var n in dataset.GetValues<ushort>(element.Tag))
                    values.Add(JsonValue.Create(n));
            }
            else if (vr == DicomVR.SS)
            {
                foreach (var n in dataset.GetValues<short>(element.Tag))
                    values.Add(JsonValue.Create(n));
            }
            else if (vr == DicomVR.UL)
            {
                foreach (var n in dataset.GetValues<uint>(element.Tag))
                    values.Add(JsonValue.Create(n));
            }
            else if (vr == DicomVR.SL)
            {
                foreach (var n in dataset.GetValues<int>(element.Tag))
                    values.Add(JsonValue.Create(n));
            }
            else if (vr == DicomVR.UV)
            {
                foreach (var n in dataset.GetValues<ulong>(element.Tag))
                    values.Add(JsonValue.Create(n));
            }
            else
            {
                foreach (var n in dataset.GetValues<long>(element.Tag))
                    values.Add(JsonValue.Create(n));
            }
        }
        else if (IsDecimalVr(vr))
        {
            foreach (var number in dataset.GetValues<double>(element.Tag))
            {
                values.Add(JsonValue.Create(number));
            }
        }
        else
        {
            foreach (var text in dataset.GetValues<string>(element.Tag))
            {
                values.Add(JsonValue.Create(text?.TrimEnd('\0', ' ')));
            }
        }

        return new JsonObject { ["vr"] = vr.Code, ["Value"] = values };
    }

    public static DicomVR VrOf(DicomTag tag) =>
        tag.DictionaryEntry.ValueRepresentations.Length > 0
            ? tag.DictionaryEntry.ValueRepresentations[0]
            : DicomVR.UN;

    /// <summary>Tags written as BulkDataURI instead of InlineBinary (pixel data and overlays).</summary>
    public static bool IsBulkTag(DicomTag tag) =>
        tag == DicomTag.PixelData ||
        tag == DicomTag.FloatPixelData ||
        tag == DicomTag.DoubleFloatPixelData ||
        tag == DicomTag.OverlayData;

    /// <summary>True when the dataset contains pixel data that could be large.</summary>
    public static bool HasPixelData(DicomDataset dataset) =>
        dataset.Contains(DicomTag.PixelData) ||
        dataset.Contains(DicomTag.FloatPixelData) ||
        dataset.Contains(DicomTag.DoubleFloatPixelData);

    private static bool IsIntegerVr(DicomVR vr) =>
        vr == DicomVR.US || vr == DicomVR.SS || vr == DicomVR.UL || vr == DicomVR.SL ||
        vr == DicomVR.SV || vr == DicomVR.UV || vr == DicomVR.IS;

    private static bool IsDecimalVr(DicomVR vr) =>
        vr == DicomVR.FL || vr == DicomVR.FD || vr == DicomVR.DS;

    public static string TagKey(DicomTag tag) =>
        ((int)tag.Group).ToString("X4", CultureInfo.InvariantCulture) +
        ((int)tag.Element).ToString("X4", CultureInfo.InvariantCulture);
}
