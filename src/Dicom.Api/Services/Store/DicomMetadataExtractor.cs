using FellowOakDicom;

namespace Dicom.Api.Services.Store;

/// <summary>Maps fo-dicom datasets to the flat records kept in PostgreSQL.</summary>
public static class DicomMetadataExtractor
{
    public static Models.Store.StudyRecord ToStudy(DicomDataset dataset) => new()
    {
        StudyInstanceUid = Required(dataset, DicomTag.StudyInstanceUID),
        PatientId = Value(dataset, DicomTag.PatientID),
        PatientName = Value(dataset, DicomTag.PatientName),
        PatientBirthDate = Value(dataset, DicomTag.PatientBirthDate),
        PatientSex = Value(dataset, DicomTag.PatientSex),
        StudyDate = Value(dataset, DicomTag.StudyDate),
        StudyTime = Value(dataset, DicomTag.StudyTime),
        AccessionNumber = Value(dataset, DicomTag.AccessionNumber),
        StudyId = Value(dataset, DicomTag.StudyID),
        StudyDescription = Value(dataset, DicomTag.StudyDescription),
        ReferringPhysicianName = Value(dataset, DicomTag.ReferringPhysicianName),
        InstitutionName = Value(dataset, DicomTag.InstitutionName)
    };

    public static Models.Store.SeriesRecord ToSeries(DicomDataset dataset) => new()
    {
        SeriesInstanceUid = Required(dataset, DicomTag.SeriesInstanceUID),
        StudyInstanceUid = Required(dataset, DicomTag.StudyInstanceUID),
        SeriesNumber = Number(dataset, DicomTag.SeriesNumber),
        SeriesDescription = Value(dataset, DicomTag.SeriesDescription),
        Modality = Value(dataset, DicomTag.Modality),
        BodyPartExamined = Value(dataset, DicomTag.BodyPartExamined)
    };

    public static Models.Store.InstanceRecord ToInstance(DicomFile file, string filePath, long fileSize)
    {
        var dataset = file.Dataset;
        return new Models.Store.InstanceRecord
        {
            SopInstanceUid = Required(dataset, DicomTag.SOPInstanceUID),
            SeriesInstanceUid = Required(dataset, DicomTag.SeriesInstanceUID),
            StudyInstanceUid = Required(dataset, DicomTag.StudyInstanceUID),
            SopClassUid = Value(dataset, DicomTag.SOPClassUID),
            InstanceNumber = Number(dataset, DicomTag.InstanceNumber),
            TransferSyntaxUid = dataset.InternalTransferSyntax?.UID.UID,
            Rows = Number(dataset, DicomTag.Rows),
            Columns = Number(dataset, DicomTag.Columns),
            NumberOfFrames = Number(dataset, DicomTag.NumberOfFrames),
            BitsAllocated = Number(dataset, DicomTag.BitsAllocated),
            PhotometricInterpretation = Value(dataset, DicomTag.PhotometricInterpretation),
            FilePath = filePath,
            FileSize = fileSize
        };
    }

    private static string Required(DicomDataset dataset, DicomTag tag) =>
        Value(dataset, tag) ?? throw new DicomDataException($"Dataset is missing required tag {tag}.");

    private static string? Value(DicomDataset dataset, DicomTag tag)
    {
        if (!dataset.TryGetString(tag, out var value) || string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        // Columns are limited in width; keep values sane.
        value = value.Trim();
        return value.Length > 500 ? value[..500] : value;
    }

    private static int? Number(DicomDataset dataset, DicomTag tag) =>
        dataset.TryGetSingleValue(tag, out int value) ? value : null;
}
