# DICOM API + Viewer (.NET 10 + PostgreSQL + Angular 17)

A proof of concept with two parts:

- **`src/Dicom.Api`** — ASP.NET Core 10 / fo-dicom API with a DICOMweb server
  (QIDO-RS, WADO-RS, STOW-RS), a PostgreSQL metadata index (EF Core code-first)
  and pixel data stored on disk.
- **`src/dicom-ui`** — Angular 17 + Angular Material application with a worklist,
  series browser, upload screen and an embedded [NgCornerstone]
  (cornerstone3D) viewer with series switching, layouts and Stack/MPR modes.

```
Dicom.slnx
samples/IMG-0004-0000*.dcm        sample DICOM series for testing
src/Dicom.Api/
  Controllers/DicomWeb/            QIDO / WADO / STOW endpoints + DICOM JSON helpers
  Controllers/DicomController.cs   process / compress / inspect / transfer-syntaxes endpoints
  Data/                            EF Core entities, DbContext, migration
  Services/Store/                  FileSystemDicomStore (files on disk + PostgreSQL index)
  Services/DicomWeb/               frame extraction, SkiaSharp rendering, multipart writer
  Options/DicomOptions.cs
  Options/DicomStoreOptions.cs
  Program.cs
src/dicom-ui/                      Angular 17 viewer front-end
docker-compose.yml                 optional local PostgreSQL 17
```

## Requirements

- .NET 10 SDK
- PostgreSQL 14+ (or `docker compose up -d` for the bundled `postgres:17`)
- Node.js 20.19+ for the Angular app (`.nvmrc` pins 20)
- On Windows, the native codec library (`fo-dicom.Codecs`) needs the
  [Visual C++ 2015-2022 Redistributable (x64)](https://aka.ms/vs/17/release/vc_redist.x64.exe).
  Without it JPEG/JPEG-LS/JPEG 2000 transcoding throws
  `Unable to load DLL 'Dicom.Native'`.

## Configure PostgreSQL

The connection string lives under `ConnectionStrings:DicomStore` and is read by
EF Core. For local development put it in `src/Dicom.Api/appsettings.Development.json`
(already present with a localhost placeholder), or set
`ConnectionStrings__DicomStore`. Do not commit real credentials.

```json
{
  "ConnectionStrings": {
    "DicomStore": "Host=localhost;Port=5432;Database=dicom;Username=dicom;Password=dicom"
  }
}
```

```powershell
# Optional local database
docker compose up -d

# Apply the EF Core migration manually (the API also does this on startup when DicomStore:AutoMigrate is true)
dotnet ef database update --project src/Dicom.Api
```

Metadata is stored in `studies`, `series` and `instances` tables. Pixel data is
written to `DicomStore:FilesRoot` (default `src/Dicom.Api/storage`) as
`{studyUid}/{seriesUid}/{sopUid}.dcm`. `samples/IMG-0004-00001.dcm` is ingested on startup
when the store is empty.

## Run the API

```powershell
dotnet run --project src/Dicom.Api --launch-profile http
```

Swagger UI: <http://localhost:5186/swagger>

## Run the UI

```powershell
cd src/dicom-ui
npm install
npm start
```

The dev server runs at <http://localhost:4200> and proxies `/dicomweb` and `/api`
to `http://localhost:5186` (see `src/dicom-ui/src/proxy.conf.json`). The viewer
needs an absolute DICOMweb root because cornerstone builds `wadors:` image IDs;
the app derives it from `window.location.origin`.

Screens:

- `/studies` — QIDO-RS worklist with filters and `/thumbnail` previews
- `/studies/:studyUid` — series cards with layout and Stack/MPR pickers
- `/viewer/:studyUid/:seriesUid` — `<nc-viewer>` with series switcher and layouts
  (`1x1`, `1x2`, `1x3`, `2x2`)
- `/upload` — drag-and-drop STOW-RS upload (no authentication in this POC)

## DICOMweb endpoints

| Method | Path | Description |
|--------|------|-------------|
| GET | `/dicomweb/studies` | QIDO-RS study search (`PatientName`, `PatientID`, `StudyDate`, `AccessionNumber`, `ModalitiesInStudy`, `limit`, `offset`, `fuzzymatching`) |
| GET | `/dicomweb/studies/{study}` | Study as DICOM JSON (`Accept: application/dicom+json`) or multipart DICOM |
| GET | `/dicomweb/studies/{study}/series` | QIDO-RS series search |
| GET | `/dicomweb/studies/{study}/instances` | QIDO-RS instance search |
| GET | `/dicomweb/studies/{study}/series/{series}/instances` | QIDO-RS instance search |
| GET | `/dicomweb/studies/{study}/metadata` | WADO-RS study metadata |
| GET | `/dicomweb/studies/{study}/series/{series}/metadata` | WADO-RS series metadata |
| GET | `/dicomweb/studies/{study}/series/{series}/instances/{sop}/metadata` | WADO-RS instance metadata |
| GET | `/dicomweb/studies/{study}/series/{series}/instances/{sop}` | WADO-RS instance (multipart/related) |
| GET | `/dicomweb/studies/{study}/series/{series}/instances/{sop}/frames/{frames}` | Raw frames (`1`, `1-3`, ...) |
| GET | `.../rendered?viewport=512&window=c,w&quality=90` | SkiaSharp JPEG rendering |
| GET | `.../thumbnail` | 160px JPEG thumbnail |
| POST | `/dicomweb/studies` | STOW-RS (multipart/related or single `application/dicom`) |

QIDO responses add `X-Total-Count`, `X-Result-Offset` and `X-Result-Limit` headers.

Examples:

```powershell
curl.exe "http://localhost:5186/dicomweb/studies?limit=10"
curl.exe "http://localhost:5186/dicomweb/studies?PatientName=Doe*&ModalitiesInStudy=CT"
curl.exe -X POST http://localhost:5186/dicomweb/studies `
  -H "Content-Type: multipart/related; type=\"application/dicom\"; boundary=BOUNDARY" `
  --data-binary "@body.multipart"
```

## REST endpoints (non-DICOMweb)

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
  -F "file=@samples/IMG-0004-00001.dcm" `
  -F "anonymize=true" `
  -F "transferSyntax=JPEG2000Lossless" `
  -o out-j2k.dcm -D headers.txt

# Compress with RLE, keep patient data
curl.exe -X POST http://localhost:5186/api/dicom/process `
  -F "file=@samples/IMG-0004-00001.dcm" `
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
  -F "file=@samples/IMG-0004-00001.dcm" `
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
curl.exe -X POST http://localhost:5186/api/dicom/inspect -F "file=@samples/IMG-0004-00001.dcm"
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
"ConnectionStrings": {
  "DicomStore": ""
},
"DicomStore": {
  "FilesRoot": "storage",
  "AutoMigrate": true,
  "IngestSamplesOnStartup": true
},
"Dicom": {
  "MaxFileSizeBytes": 209715200,
  "AnonymizeByDefault": true,
  "RemovePrivateTagsByDefault": true,
  "DefaultTransferSyntax": "keep"
}
```

`DicomStore:FilesRoot` is resolved relative to the content root unless absolute.
`AutoMigrate` applies EF Core migrations on startup. `IngestSamplesOnStartup`
imports `samples/*.dcm` when the database has no instances.

`DefaultTransferSyntax` is used when the request omits `transferSyntax`; set it
to e.g. `JPEG2000Lossless` to always compress.

[NgCornerstone]: https://github.com/yanqzsu/ng-corner
