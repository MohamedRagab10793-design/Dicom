using System.Reflection;
using Dicom.Api.Middleware;
using Dicom.Api.Options;
using Dicom.Api.Services;
using FellowOakDicom;
using FellowOakDicom.Imaging.NativeCodec;
using Microsoft.AspNetCore.Http.Features;

var builder = WebApplication.CreateBuilder(args);

var dicomOptions = builder.Configuration
    .GetSection(DicomOptions.SectionName)
    .Get<DicomOptions>() ?? new DicomOptions();

builder.WebHost.ConfigureKestrel(options =>
    options.Limits.MaxRequestBodySize = dicomOptions.MaxFileSizeBytes + (1024L * 1024L));

// fo-dicom services, including the native codecs (JPEG, JPEG-LS, JPEG 2000, HTJ2K, RLE).
builder.Services.AddFellowOakDicom()
    .AddTranscoderManager<NativeTranscoderManager>();

builder.Services.Configure<DicomOptions>(builder.Configuration.GetSection(DicomOptions.SectionName));
builder.Services.Configure<FormOptions>(options =>
    options.MultipartBodyLengthLimit = dicomOptions.MaxFileSizeBytes + (1024L * 1024L));

builder.Services.AddSingleton<IDicomProcessingService, DicomProcessingService>();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath);
    }
});

var app = builder.Build();

// Let fo-dicom's static helpers (DicomFile.Open, DicomTranscoder, ...) resolve services from the ASP.NET Core container.
DicomSetupBuilder.UseServiceProvider(app.Services);

app.UseMiddleware<DicomExceptionMiddleware>();

app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "DICOM API v1");
    options.DisplayRequestDuration();
});

app.MapGet("/", () => Results.Redirect("/swagger"));
app.MapControllers();

app.Run();
