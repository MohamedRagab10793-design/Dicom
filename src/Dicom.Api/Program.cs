using System.Reflection;
using Dicom.Api.Data;
using Dicom.Api.Middleware;
using Dicom.Api.Options;
using Dicom.Api.Services;
using Dicom.Api.Services.DicomWeb;
using Dicom.Api.Services.Store;
using FellowOakDicom;
using FellowOakDicom.Imaging.Codec;
using FellowOakDicom.Imaging.NativeCodec;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var dicomOptions = builder.Configuration
    .GetSection(DicomOptions.SectionName)
    .Get<DicomOptions>() ?? new DicomOptions();

var storeOptions = builder.Configuration
    .GetSection(DicomStoreOptions.SectionName)
    .Get<DicomStoreOptions>() ?? new DicomStoreOptions();

var connectionString = builder.Configuration.GetConnectionString("DicomStore");
var hasConnectionString = !string.IsNullOrWhiteSpace(connectionString);
connectionString ??= "Host=localhost;Port=5432;Database=dicom;Username=dicom;Password=dicom";

builder.WebHost.ConfigureKestrel(options =>
    options.Limits.MaxRequestBodySize = dicomOptions.MaxFileSizeBytes + (1024L * 1024L));

// fo-dicom services, including the native codecs (JPEG, JPEG-LS, JPEG 2000, HTJ2K, RLE).
builder.Services.AddFellowOakDicom()
    .AddTranscoderManager<NativeTranscoderManager>();

builder.Services.Configure<DicomOptions>(builder.Configuration.GetSection(DicomOptions.SectionName));
builder.Services.Configure<DicomStoreOptions>(builder.Configuration.GetSection(DicomStoreOptions.SectionName));
builder.Services.Configure<FormOptions>(options =>
    options.MultipartBodyLengthLimit = dicomOptions.MaxFileSizeBytes + (1024L * 1024L));

builder.Services.AddDbContextFactory<DicomDbContext>(options => options
    .UseNpgsql(connectionString)
    .UseSnakeCaseNamingConvention());

builder.Services.AddSingleton<IDicomProcessingService, DicomProcessingService>();
builder.Services.AddSingleton<IDicomStore, FileSystemDicomStore>();
builder.Services.AddSingleton<FrameProvider>();
builder.Services.AddSingleton<RenderedImageProvider>();

builder.Services.AddCors(options => options.AddPolicy("Dev", policy => policy
    .AllowAnyOrigin()
    .AllowAnyMethod()
    .AllowAnyHeader()
    .WithExposedHeaders("X-Total-Count", "X-Result-Offset", "X-Result-Limit")));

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

app.UseCors("Dev");
app.UseDefaultFiles();

// WASM is used by the cornerstone codecs; make sure it is served with the right MIME type.
var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".wasm"] = "application/wasm";
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypes });

app.MapGet("/", () => Results.Redirect("/swagger"));
app.MapControllers();

// Angular shell, when it has been built into wwwroot.
if (File.Exists(Path.Combine(app.Environment.WebRootPath ?? app.Environment.ContentRootPath, "index.html")))
{
    app.MapFallbackToFile("/{*path}", "index.html");
}

app.Run();

