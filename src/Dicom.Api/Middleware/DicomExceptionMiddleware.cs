using Dicom.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Dicom.Api.Middleware;

/// <summary>
/// Converts expected DICOM processing failures into RFC 7807 problem responses.
/// </summary>
public sealed class DicomExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<DicomExceptionMiddleware> _logger;
    private readonly IWebHostEnvironment _environment;

    public DicomExceptionMiddleware(
        RequestDelegate next,
        ILogger<DicomExceptionMiddleware> logger,
        IWebHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (DicomProcessingException ex)
        {
            _logger.LogWarning(ex, "DICOM processing failed with status {StatusCode}: {Message}", ex.StatusCode, ex.Message);
            await WriteProblemAsync(context, ex.StatusCode, "DICOM processing failed", ex.Message);
        }
        catch (Exception ex)
        {
            var isCodecLoadFailure = ex is DllNotFoundException or BadImageFormatException ||
                                     ex.ToString().Contains("Dicom.Native", StringComparison.OrdinalIgnoreCase);

            var detail = isCodecLoadFailure
                ? "The native fo-dicom.Codecs library could not be loaded. On Windows install the Visual C++ 2015-2022 " +
                  "Redistributable (x64) and make sure Dicom.Native.dll is deployed next to the application."
                : _environment.IsDevelopment()
                    ? ex.Message
                    : "An unexpected error occurred while processing the DICOM file.";

            _logger.LogError(ex, "Unhandled exception while processing a DICOM request");
            await WriteProblemAsync(context, StatusCodes.Status500InternalServerError, "Unexpected error", detail);
        }
    }

    private static async Task WriteProblemAsync(HttpContext context, int statusCode, string title, string detail)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = statusCode;

        await context.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = context.Request.Path
        });
    }
}
