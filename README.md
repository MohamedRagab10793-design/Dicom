# DICOM API (.NET 10 + fo-dicom)

A small ASP.NET Core Web API that accepts a `.dcm` file, reads it with
[fo-dicom](https://github.com/fo-dicom/fo-dicom), optionally removes patient/PHI
information, optionally compresses the pixel data (transcoding), and returns the
result as a new `.dcm` file.

```
Dicom.slnx
samples/sample.dcm                 synthetic CT slice for testing (fake patient data)
src/Dicom.Api/
  Controllers/DicomController.cs   process / compress / inspect / transfer-syntaxes endpoints
  Services/DicomProcessingService.cs
  Services/DicomTransferSyntaxes.cs
  Services/DicomProcessingException.cs
  Middleware/DicomExceptionMiddleware.cs
  Options/DicomOptions.cs
  Program.cs
```

## Requirements

- .NET 10 SDK
- On Windows, the native codec library (`fo-dicom.Codecs`) needs the
  [Visual C++ 2015-2022 Redistributable (x64)](https://aka.ms/vs/17/release/vc_redist.x64.exe).
  Without it JPEG/JPEG-LS/JPEG 2000 transcoding throws
  `Unable to load DLL 'Dicom.Native'`.

## Run

```powershell
dotnet run --project src/Dicom.Api --launch-profile http
```

Swagger UI: <http://localhost:5186/swagger>

## Endpoints

### `POST /api/dicom/process`

Multipart form upload. Returns `application/dicom` with a `Content-Disposition`
file name and diagnostic headers (`X-Dicom-Output-Transfer-Syntax`,
`X-Dicom-Anonymized`, `X-Dicom-Output-Size`, ...).

| Form field          | Type   | Default | Description |
|---------------------|--------|---------|-------------|
| `file`              | file   | required| The `.dcm` file |
| `anonymize`         | bool   | `true`  | Remove patient/PHI/institution information |
| `removePrivateTags` | bool   | `true`  | Remove all private (odd-group) tags |
| `transferSyntax`    | string | `keep`  | Target syntax name or UID (see below) |

Examples:

```powershell
# Anonymize and compress losslessly with JPEG 2000
curl.exe -X POST http://localhost:5186/api/dicom/process `
  -F "file=@samples/sample.dcm" `
  -F "anonymize=true" `
  -F "transferSyntax=JPEG2000Lossless" `
  -o out-j2k.dcm -D headers.txt

# Compress with RLE, keep patient data
curl.exe -X POST http://localhost:5186/api/dicom/process `
  -F "file=@samples/sample.dcm" `
  -F "anonymize=false" `
  -F "transferSyntax=RLELossless" `
  -o out-rle.dcm

# Decompress a compressed file back to uncompressed explicit VR little endian
curl.exe -X POST http://localhost:5186/api/dicom/process `
  -F "file=@out-j2k.dcm" `
  -F "transferSyntax=ExplicitVRLittleEndian" `
  -o out-raw.dcm
```

### `POST /api/dicom/compress`

Multipart form upload that compresses the pixel data with a fixed, enum-based
compression type and returns the resulting `application/dicom` file. Unlike
`process`, it never anonymizes or removes tags; the dataset is left untouched.

| Form field        | Type   | Default  | Description |
|-------------------|--------|----------|-------------|
| `file`            | file   | required | The `.dcm` file |
| `compressionType` | enum   | required | One of the `DicomCompressionType` names (see below) |

Compression type values: `Jpeg2000Lossless`, `Jpeg2000Lossy`, `Htj2kLossless`,
`Htj2kLosslessRpcl`, `Htj2kLossy`, `JpegLsLossless`, `JpegLsNearLossless`,
`JpegLossless`, `JpegLosslessSv1`, `JpegBaseline8Bit`, `JpegExtended12Bit`,
`RleLossless`. Values are matched case-insensitively.

Examples:

```powershell
# Compress losslessly with JPEG 2000
curl.exe -X POST http://localhost:5186/api/dicom/compress `
  -F "file=@samples/sample.dcm" `
  -F "compressionType=Jpeg2000Lossless" `
  -o out-compressed.dcm -D headers.txt

# Recompress an already compressed file with RLE
curl.exe -X POST http://localhost:5186/api/dicom/compress `
  -F "file=@out-compressed.dcm" `
  -F "compressionType=RleLossless" `
  -o out-rle.dcm
```

### `GET /api/dicom/compression-types`

Lists the accepted `DicomCompressionType` values with the transfer syntax they
map to, whether they are lossy, and whether the codec is available.

### `POST /api/dicom/inspect`

Reads the file and returns a JSON metadata summary (modality, UIDs, rows/columns,
bits allocated, photometric interpretation, frame count, tag count, ...).

```powershell
curl.exe -X POST http://localhost:5186/api/dicom/inspect -F "file=@samples/sample.dcm"
```

### `GET /api/dicom/transfer-syntaxes`

Lists the known target syntaxes and whether the corresponding codec is loaded.

## Compression / transcoding

`fo-dicom.Codecs` registers native codecs for:

| Name | Lossless | Notes |
|------|----------|-------|
| `RLELossless` | yes | simple and fast, modest compression |
| `JPEG2000Lossless`, `JPEG2000` | yes / no | usually best compression ratio |
| `JPEGLSLossless`, `JPEGLSNearLossless` | yes / near | good for medical images |
| `JPEGLossless`, `JPEGLosslessSV1` | yes | older lossless JPEG |
| `JPEGBaseline8Bit`, `JPEGExtended12Bit` | no | widely supported lossy JPEG |
| `HTJ2KLossless`, `HTJ2KLosslessRPCL`, `HTJ2K` | yes / no | high-throughput JPEG 2000 |
| `ExplicitVRLittleEndian`, `ImplicitVRLittleEndian`, `ExplicitVRBigEndian` | yes | uncompressed (use to decompress) |
| `DeflatedExplicitVRLittleEndian` | yes | dataset deflate, pixel data untouched |

Any other transfer syntax UID known to fo-dicom can be passed as a UID string.
Non-image objects (structured reports, presentations, ...) keep their syntax
because there is no pixel data to compress.

## Anonymization

When `anonymize=true` the service:

1. Runs fo-dicom's `DicomAnonymizer` with the **Basic Application Confidentiality
   Profile** (replaces patient names/IDs, remaps UIDs, resets dates, ...).
2. Explicitly removes a curated list of patient/institution identifying tags
   (`PatientName`, `PatientID`, `PatientBirthDate`, `AccessionNumber`,
   `InstitutionName`, `ReferringPhysicianName`, `StudyDescription`, ...).
3. Sets `PatientIdentityRemoved = YES` and a `DeidentificationMethod` description.

**Limitations:** burned-in pixel annotations are not removed, and UIDs are
remapped per file, so cross-file references (study/series consistency across
multiple requests) are not preserved. Use a UID mapping table or a shared
`DicomAnonymizer` instance if you need that.

## Configuration (`appsettings.json`)

```json
"Dicom": {
  "MaxFileSizeBytes": 209715200,
  "AnonymizeByDefault": true,
  "RemovePrivateTagsByDefault": true,
  "DefaultTransferSyntax": "keep"
}
```

`DefaultTransferSyntax` is used when the request omits `transferSyntax`; set it
to e.g. `JPEG2000Lossless` to always compress.
