using Dicom.Api.Models.Store;
using FellowOakDicom;

namespace Dicom.Api.Services.DicomWeb;

/// <summary>Builds QIDO-RS DICOM JSON datasets from the PostgreSQL records.</summary>
public static class DicomWebJson
{
    public static DicomDataset ToDataset(StudyRecord study)
    {
        var dataset = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian);
        dataset.AddOrUpdate(DicomTag.StudyInstanceUID, study.StudyInstanceUid);
        AddIfPresent(dataset, DicomTag.PatientName, study.PatientName);
        AddIfPresent(dataset, DicomTag.PatientID, study.PatientId);
        AddIfPresent(dataset, DicomTag.PatientBirthDate, study.PatientBirthDate);
        AddIfPresent(dataset, DicomTag.PatientSex, study.PatientSex);
        AddIfPresent(dataset, DicomTag.StudyDate, study.StudyDate);
        AddIfPresent(dataset, DicomTag.StudyTime, study.StudyTime);
        AddIfPresent(dataset, DicomTag.AccessionNumber, study.AccessionNumber);
        AddIfPresent(dataset, DicomTag.StudyID, study.StudyId);
        AddIfPresent(dataset, DicomTag.StudyDescription, study.StudyDescription);
        AddIfPresent(dataset, DicomTag.ReferringPhysicianName, study.ReferringPhysicianName);
        AddIfPresent(dataset, DicomTag.InstitutionName, study.InstitutionName);

        if (!string.IsNullOrWhiteSpace(study.ModalitiesInStudy))
        {
            dataset.AddOrUpdate(DicomTag.ModalitiesInStudy,
                study.ModalitiesInStudy.Split('\\', StringSplitOptions.RemoveEmptyEntries));
        }

        dataset.AddOrUpdate(DicomTag.NumberOfStudyRelatedSeries, study.NumSeries.ToString());
        dataset.AddOrUpdate(DicomTag.NumberOfStudyRelatedInstances, study.NumInstances.ToString());
        return dataset;
    }

    public static DicomDataset ToDataset(SeriesRecord series)
    {
        var dataset = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian);
        dataset.AddOrUpdate(DicomTag.SeriesInstanceUID, series.SeriesInstanceUid);
        dataset.AddOrUpdate(DicomTag.StudyInstanceUID, series.StudyInstanceUid);
        AddIfPresent(dataset, DicomTag.SeriesDescription, series.SeriesDescription);
        AddIfPresent(dataset, DicomTag.Modality, series.Modality);
        AddIfPresent(dataset, DicomTag.BodyPartExamined, series.BodyPartExamined);
        if (series.SeriesNumber is { } number)
        {
            dataset.AddOrUpdate(DicomTag.SeriesNumber, number.ToString());
        }

        dataset.AddOrUpdate(DicomTag.NumberOfSeriesRelatedInstances, series.NumInstances.ToString());
        return dataset;
    }

    public static DicomDataset ToDataset(InstanceRecord instance)
    {
        var dataset = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian);
        dataset.AddOrUpdate(DicomTag.SOPInstanceUID, instance.SopInstanceUid);
        dataset.AddOrUpdate(DicomTag.SeriesInstanceUID, instance.SeriesInstanceUid);
        dataset.AddOrUpdate(DicomTag.StudyInstanceUID, instance.StudyInstanceUid);
        AddIfPresent(dataset, DicomTag.SOPClassUID, instance.SopClassUid);
        AddIfPresent(dataset, DicomTag.PhotometricInterpretation, instance.PhotometricInterpretation);

        if (instance.InstanceNumber is { } instanceNumber)
        {
            dataset.AddOrUpdate(DicomTag.InstanceNumber, instanceNumber.ToString());
        }

        if (instance.Rows is { } rows)
        {
            dataset.AddOrUpdate(DicomTag.Rows, (ushort)rows);
        }

        if (instance.Columns is { } columns)
        {
            dataset.AddOrUpdate(DicomTag.Columns, (ushort)columns);
        }

        if (instance.BitsAllocated is { } bits)
        {
            dataset.AddOrUpdate(DicomTag.BitsAllocated, (ushort)bits);
        }

        if (instance.NumberOfFrames is > 1)
        {
            dataset.AddOrUpdate(DicomTag.NumberOfFrames, instance.NumberOfFrames.Value.ToString());
        }

        return dataset;
    }

    private static void AddIfPresent(DicomDataset dataset, DicomTag tag, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        try
        {
            if (tag == DicomTag.PatientName || tag == DicomTag.ReferringPhysicianName)
            {
                dataset.AddOrUpdate(new DicomPersonName(tag, value.Trim()));
                return;
            }

            dataset.AddOrUpdate(tag, value.Trim());
        }
        catch (DicomValidationException)
        {
            // Values that do not fit the tag's VR are skipped rather than failing the whole response.
            dataset.AddOrUpdate(new DicomLongString(tag, value.Trim()));
        }
    }
}
