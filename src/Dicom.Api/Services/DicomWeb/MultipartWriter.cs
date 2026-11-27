using System.Text;

namespace Dicom.Api.Services.DicomWeb;

/// <summary>Streams multipart/related bodies (PS3.18 8.2) without buffering the whole response.</summary>
public sealed class MultipartWriter
{
    public MultipartWriter(string boundary)
    {
        Boundary = boundary;
    }

    public string Boundary { get; }

    public string ContentType(string type) => $"multipart/related; type=\"{type}\"; boundary={Boundary}";

    public async Task WritePartAsync(
        Stream output,
        string contentType,
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken)
    {
        var header = new StringBuilder()
            .Append("--").Append(Boundary).Append("\r\n")
            .Append("Content-Type: ").Append(contentType).Append("\r\n")
            .Append("Content-Length: ").Append(data.Length).Append("\r\n")
            .Append("\r\n")
            .ToString();

        await output.WriteAsync(Encoding.ASCII.GetBytes(header), cancellationToken);
        await output.WriteAsync(data, cancellationToken);
        await output.WriteAsync("\r\n"u8.ToArray(), cancellationToken);
    }

    public async Task WriteEndAsync(Stream output, CancellationToken cancellationToken) =>
        await output.WriteAsync(Encoding.ASCII.GetBytes($"--{Boundary}--\r\n"), cancellationToken);
}
