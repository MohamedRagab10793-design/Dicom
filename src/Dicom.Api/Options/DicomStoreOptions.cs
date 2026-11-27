namespace Dicom.Api.Options;

/// <summary>
/// Settings for the DICOM storage layer, bound from the "DicomStore" section of appsettings.json.
/// The database connection is read from ConnectionStrings:DicomStore.
/// </summary>
public sealed class DicomStoreOptions
{
    public const string SectionName = "DicomStore";

    /// <summary>Folder where the .dcm files are stored, relative to the content root unless absolute.</summary>
    public string FilesRoot { get; set; } = "storage";

    /// <summary>Apply EF Core migrations on startup.</summary>
    public bool AutoMigrate { get; set; } = true;

    /// <summary>Ingest samples/*.dcm when the store is empty (handy for a POC).</summary>
    public bool IngestSamplesOnStartup { get; set; } = true;
}
