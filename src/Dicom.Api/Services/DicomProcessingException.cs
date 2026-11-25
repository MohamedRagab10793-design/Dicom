namespace Dicom.Api.Services;

/// <summary>
/// Represents an expected failure while reading or processing a DICOM file.
/// </summary>
public sealed class DicomProcessingException : Exception
{
    public DicomProcessingException(int statusCode, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
    }

    public int StatusCode { get; }
}
