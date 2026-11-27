using Dicom.Api.Data;
using Dicom.Api.Data.Entities;
using Dicom.Api.Models.Store;
using Dicom.Api.Options;
using FellowOakDicom;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dicom.Api.Services.Store;

/// <summary>
/// Stores DICOM files under {FilesRoot}/{study}/{series}/{sop}.dcm and keeps a
/// PostgreSQL index of study/series/instance attributes for QIDO-RS.
/// </summary>
public sealed class FileSystemDicomStore : IDicomStore
{
    private const long MaxInstanceSize = 512L * 1024L * 1024L;

    private readonly IDbContextFactory<DicomDbContext> _dbFactory;
    private readonly string _filesRoot;
    private readonly ILogger<FileSystemDicomStore> _logger;

    public FileSystemDicomStore(
        IDbContextFactory<DicomDbContext> dbFactory,
        IOptions<DicomStoreOptions> options,
        IHostEnvironment environment,
        ILogger<FileSystemDicomStore> logger)
    {
        _dbFactory = dbFactory;
        _filesRoot = Path.GetFullPath(
            Path.IsPathRooted(options.Value.FilesRoot)
                ? options.Value.FilesRoot
                : Path.Combine(environment.ContentRootPath, options.Value.FilesRoot));
        _logger = logger;

        Directory.CreateDirectory(_filesRoot);
    }

    public async Task<StoreIngestResult> IngestAsync(DicomFile file, byte[] content, CancellationToken cancellationToken = default)
    {
        if (content.LongLength > MaxInstanceSize)
        {
            throw new DicomProcessingException(
                StatusCodes.Status413PayloadTooLarge,
                $"DICOM instance is {content.LongLength} bytes, which exceeds the {MaxInstanceSize} byte limit.");
        }

        var study = DicomMetadataExtractor.ToStudy(file.Dataset);
        var series = DicomMetadataExtractor.ToSeries(file.Dataset);
        var sopUid = RequireUid(file.Dataset, DicomTag.SOPInstanceUID);

        var relativePath = Path.Combine(
            SafeUid(study.StudyInstanceUid),
            SafeUid(series.SeriesInstanceUid),
            SafeUid(sopUid) + ".dcm");
        var absolutePath = Path.Combine(_filesRoot, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);

        var tempPath = absolutePath + ".tmp";
        await File.WriteAllBytesAsync(tempPath, content, cancellationToken);
        File.Move(tempPath, absolutePath, overwrite: true);

        var instance = DicomMetadataExtractor.ToInstance(file, relativePath.Replace('\\', '/'), content.LongLength);
        var now = DateTime.UtcNow;

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var instanceEntity = await db.Instances.FindAsync([sopUid], cancellationToken);
        var replaced = instanceEntity is not null;
        if (instanceEntity is null)
        {
            instanceEntity = new InstanceEntity { SopInstanceUid = sopUid, CreatedAt = now };
            db.Instances.Add(instanceEntity);
        }

        Copy(instance, instanceEntity, now);

        var seriesEntity = await db.Series.FindAsync([series.SeriesInstanceUid], cancellationToken);
        if (seriesEntity is null)
        {
            seriesEntity = new SeriesEntity
            {
                SeriesInstanceUid = series.SeriesInstanceUid,
                StudyInstanceUid = study.StudyInstanceUid,
                CreatedAt = now
            };
            db.Series.Add(seriesEntity);
        }

        seriesEntity.SeriesNumber ??= series.SeriesNumber;
        seriesEntity.SeriesDescription = Pick(series.SeriesDescription, seriesEntity.SeriesDescription);
        seriesEntity.Modality = Pick(series.Modality, seriesEntity.Modality);
        seriesEntity.BodyPartExamined = Pick(series.BodyPartExamined, seriesEntity.BodyPartExamined);
        seriesEntity.UpdatedAt = now;

        var studyEntity = await db.Studies.FindAsync([study.StudyInstanceUid], cancellationToken);
        if (studyEntity is null)
        {
            studyEntity = new StudyEntity
            {
                StudyInstanceUid = study.StudyInstanceUid,
                CreatedAt = now
            };
            db.Studies.Add(studyEntity);
        }

        studyEntity.PatientId = Pick(study.PatientId, studyEntity.PatientId);
        studyEntity.PatientName = Pick(study.PatientName, studyEntity.PatientName);
        studyEntity.PatientBirthDate = Pick(study.PatientBirthDate, studyEntity.PatientBirthDate);
        studyEntity.PatientSex = Pick(study.PatientSex, studyEntity.PatientSex);
        studyEntity.StudyDate = Pick(study.StudyDate, studyEntity.StudyDate);
        studyEntity.StudyTime = Pick(study.StudyTime, studyEntity.StudyTime);
        studyEntity.AccessionNumber = Pick(study.AccessionNumber, studyEntity.AccessionNumber);
        studyEntity.StudyId = Pick(study.StudyId, studyEntity.StudyId);
        studyEntity.StudyDescription = Pick(study.StudyDescription, studyEntity.StudyDescription);
        studyEntity.ReferringPhysicianName = Pick(study.ReferringPhysicianName, studyEntity.ReferringPhysicianName);
        studyEntity.InstitutionName = Pick(study.InstitutionName, studyEntity.InstitutionName);
        studyEntity.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);

        // Recompute the aggregates shown by QIDO-RS.
        seriesEntity.NumInstances = await db.Instances
            .CountAsync(x => x.SeriesInstanceUid == series.SeriesInstanceUid, cancellationToken);

        studyEntity.NumSeries = await db.Series
            .CountAsync(x => x.StudyInstanceUid == study.StudyInstanceUid, cancellationToken);
        studyEntity.NumInstances = await db.Instances
            .CountAsync(x => x.StudyInstanceUid == study.StudyInstanceUid, cancellationToken);

        var modalities = await db.Series
            .Where(x => x.StudyInstanceUid == study.StudyInstanceUid && x.Modality != null && x.Modality != "")
            .Select(x => x.Modality!)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync(cancellationToken);
        studyEntity.ModalitiesInStudy = modalities.Count > 0 ? string.Join('\\', modalities) : null;
        studyEntity.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        _logger.LogInformation(
            "Ingested {SopInstanceUid} ({StudyInstanceUid}/{SeriesInstanceUid}), replaced={Replaced}, {Bytes} bytes",
            sopUid, study.StudyInstanceUid, series.SeriesInstanceUid, replaced, content.LongLength);

        return new StoreIngestResult(study.StudyInstanceUid, series.SeriesInstanceUid, sopUid, replaced, content.LongLength);
    }

    public async Task<StudyRecord?> GetStudyAsync(string studyInstanceUid, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var study = await db.Studies.AsNoTracking()
            .FirstOrDefaultAsync(x => x.StudyInstanceUid == studyInstanceUid, cancellationToken);
        return study is null ? null : ToRecord(study);
    }

    public async Task<SeriesRecord?> GetSeriesAsync(
        string studyInstanceUid,
        string seriesInstanceUid,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var series = await db.Series.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.StudyInstanceUid == studyInstanceUid && x.SeriesInstanceUid == seriesInstanceUid,
                cancellationToken);
        return series is null ? null : ToRecord(series);
    }

    public async Task<InstanceRecord?> GetInstanceAsync(
        string studyInstanceUid,
        string seriesInstanceUid,
        string sopInstanceUid,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var instance = await db.Instances.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.StudyInstanceUid == studyInstanceUid &&
                     x.SeriesInstanceUid == seriesInstanceUid &&
                     x.SopInstanceUid == sopInstanceUid,
                cancellationToken);
        return instance is null ? null : ToRecord(instance);
    }

    public async Task<InstanceRecord?> GetInstanceAsync(string sopInstanceUid, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var instance = await db.Instances.AsNoTracking()
            .FirstOrDefaultAsync(x => x.SopInstanceUid == sopInstanceUid, cancellationToken);
        return instance is null ? null : ToRecord(instance);
    }

    public async Task<QueryResult<StudyRecord>> QueryStudiesAsync(
        DicomWebQuery query,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var studies = db.Studies.AsNoTracking();
        foreach (var filter in query.Filters.Where(f => !string.IsNullOrWhiteSpace(f.Value)))
        {
            studies = ApplyStudyFilter(studies, filter, query.FuzzyMatching);
        }

        var limit = NormalizeLimit(query.Limit);
        var offset = Math.Max(0, query.Offset);

        var total = await studies.CountAsync(cancellationToken);
        var items = await studies
            .OrderByDescending(x => x.StudyDate)
            .ThenByDescending(x => x.StudyTime)
            .ThenBy(x => x.StudyInstanceUid)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return new QueryResult<StudyRecord>(items.Select(ToRecord).ToList(), total, offset, limit);
    }

    public async Task<QueryResult<SeriesRecord>> QuerySeriesAsync(
        string studyInstanceUid,
        DicomWebQuery query,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var series = db.Series.AsNoTracking().Where(x => x.StudyInstanceUid == studyInstanceUid);
        foreach (var filter in query.Filters.Where(f => !string.IsNullOrWhiteSpace(f.Value)))
        {
            series = ApplySeriesFilter(series, filter, query.FuzzyMatching);
        }

        var limit = NormalizeLimit(query.Limit);
        var offset = Math.Max(0, query.Offset);

        var total = await series.CountAsync(cancellationToken);
        var items = await series
            .OrderBy(x => x.SeriesNumber)
            .ThenBy(x => x.SeriesInstanceUid)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return new QueryResult<SeriesRecord>(items.Select(ToRecord).ToList(), total, offset, limit);
    }

    public async Task<QueryResult<InstanceRecord>> QueryInstancesAsync(
        string? studyInstanceUid,
        string? seriesInstanceUid,
        DicomWebQuery query,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var instances = db.Instances.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(studyInstanceUid))
        {
            instances = instances.Where(x => x.StudyInstanceUid == studyInstanceUid);
        }

        if (!string.IsNullOrWhiteSpace(seriesInstanceUid))
        {
            instances = instances.Where(x => x.SeriesInstanceUid == seriesInstanceUid);
        }

        foreach (var filter in query.Filters.Where(f => !string.IsNullOrWhiteSpace(f.Value)))
        {
            instances = ApplyInstanceFilter(instances, filter, query.FuzzyMatching);
        }

        var limit = NormalizeLimit(query.Limit);
        var offset = Math.Max(0, query.Offset);

        var total = await instances.CountAsync(cancellationToken);
        var items = await instances
            .OrderBy(x => x.InstanceNumber)
            .ThenBy(x => x.SopInstanceUid)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return new QueryResult<InstanceRecord>(items.Select(ToRecord).ToList(), total, offset, limit);
    }

    public async Task<IReadOnlyList<InstanceRecord>> GetStudyInstancesAsync(
        string studyInstanceUid,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var items = await db.Instances.AsNoTracking()
            .Where(x => x.StudyInstanceUid == studyInstanceUid)
            .OrderBy(x => x.SeriesInstanceUid)
            .ThenBy(x => x.InstanceNumber)
            .ThenBy(x => x.SopInstanceUid)
            .ToListAsync(cancellationToken);

        return items.Select(ToRecord).ToList();
    }

    public async Task<IReadOnlyList<InstanceRecord>> GetSeriesInstancesAsync(
        string studyInstanceUid,
        string seriesInstanceUid,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var items = await db.Instances.AsNoTracking()
            .Where(x => x.StudyInstanceUid == studyInstanceUid && x.SeriesInstanceUid == seriesInstanceUid)
            .OrderBy(x => x.InstanceNumber)
            .ThenBy(x => x.SopInstanceUid)
            .ToListAsync(cancellationToken);

        return items.Select(ToRecord).ToList();
    }

    public Task<byte[]> ReadBytesAsync(InstanceRecord instance, CancellationToken cancellationToken = default) =>
        File.ReadAllBytesAsync(GetAbsolutePath(instance), cancellationToken);

    public Task<DicomFile> OpenAsync(InstanceRecord instance, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = GetAbsolutePath(instance);
        if (!File.Exists(path))
        {
            throw new DicomProcessingException(
                StatusCodes.Status404NotFound,
                $"The file for instance '{instance.SopInstanceUid}' is missing from the store.");
        }

        return Task.FromResult(DicomFile.Open(path, FileReadOption.ReadAll));
    }

    public async Task<int> CountInstancesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.Instances.CountAsync(cancellationToken);
    }

    // ---------------------------------------------------------------- filtering

    private static IQueryable<StudyEntity> ApplyStudyFilter(
        IQueryable<StudyEntity> query,
        QidoFilter filter,
        bool fuzzy)
    {
        var value = filter.Value.Trim();

        switch (filter.Attribute.ToLowerInvariant())
        {
            case "patientname":
                var name = LikePattern(value, fuzzy);
                return query.Where(x => EF.Functions.ILike(x.PatientName!, name));
            case "patientid":
                var patientId = LikePattern(value, fuzzy);
                return query.Where(x => EF.Functions.ILike(x.PatientId!, patientId));
            case "accessionnumber":
                var accession = LikePattern(value, fuzzy);
                return query.Where(x => EF.Functions.ILike(x.AccessionNumber!, accession));
            case "studyid":
                return query.Where(x => x.StudyId == value);
            case "studydescription":
                var description = LikePattern(value, fuzzy);
                return query.Where(x => EF.Functions.ILike(x.StudyDescription!, description));
            case "modalitiesinstudy":
                var modality = LikePattern(value, fuzzy);
                return query.Where(x => EF.Functions.ILike(x.ModalitiesInStudy!, modality));
            case "referringphysicianname":
                var physician = LikePattern(value, fuzzy);
                return query.Where(x => EF.Functions.ILike(x.ReferringPhysicianName!, physician));
            case "institutionname":
                var institution = LikePattern(value, fuzzy);
                return query.Where(x => EF.Functions.ILike(x.InstitutionName!, institution));
            case "studyinstanceuid":
                return query.Where(x => x.StudyInstanceUid == value);
            case "patientsex":
                return query.Where(x => x.PatientSex == value);
            case "studydate":
                return ApplyStudyDateRange(query, value);
            case "studytime":
                var time = LikePattern(value, fuzzy);
                return query.Where(x => EF.Functions.ILike(x.StudyTime!, time));
            default:
                return query;
        }
    }

    private static IQueryable<SeriesEntity> ApplySeriesFilter(
        IQueryable<SeriesEntity> query,
        QidoFilter filter,
        bool fuzzy)
    {
        var value = filter.Value.Trim();

        switch (filter.Attribute.ToLowerInvariant())
        {
            case "seriesdescription":
                var description = LikePattern(value, fuzzy);
                return query.Where(x => EF.Functions.ILike(x.SeriesDescription!, description));
            case "bodypartexamined":
                var bodyPart = LikePattern(value, fuzzy);
                return query.Where(x => EF.Functions.ILike(x.BodyPartExamined!, bodyPart));
            case "modality":
                var modality = LikePattern(value, fuzzy);
                return query.Where(x => EF.Functions.ILike(x.Modality!, modality));
            case "seriesinstanceuid":
                return query.Where(x => x.SeriesInstanceUid == value);
            case "seriesnumber":
                return int.TryParse(value, out var number)
                    ? query.Where(x => x.SeriesNumber == number)
                    : query;
            default:
                return query;
        }
    }

    private static IQueryable<InstanceEntity> ApplyInstanceFilter(
        IQueryable<InstanceEntity> query,
        QidoFilter filter,
        bool fuzzy)
    {
        var value = filter.Value.Trim();

        switch (filter.Attribute.ToLowerInvariant())
        {
            case "sopinstanceuid":
                return query.Where(x => x.SopInstanceUid == value);
            case "sopclassuid":
                return query.Where(x => x.SopClassUid == value);
            case "instanceNumber":
            case "instancenumber":
                return int.TryParse(value, out var instanceNumber)
                    ? query.Where(x => x.InstanceNumber == instanceNumber)
                    : query;
            case "rows":
                return int.TryParse(value, out var rows) ? query.Where(x => x.Rows == rows) : query;
            case "columns":
                return int.TryParse(value, out var columns) ? query.Where(x => x.Columns == columns) : query;
            case "photometricinterpretation":
                var photometric = LikePattern(value, fuzzy);
                return query.Where(x => EF.Functions.ILike(x.PhotometricInterpretation!, photometric));
            default:
                return query;
        }
    }

    private static IQueryable<StudyEntity> ApplyStudyDateRange(IQueryable<StudyEntity> query, string value)
    {
        var parts = value.Split('-', 2);
        if (parts.Length == 1)
        {
            var exact = parts[0].Trim();
            return query.Where(x => x.StudyDate == exact);
        }

        var from = parts[0].Trim();
        var to = parts[1].Trim();

        if (from.Length > 0)
        {
            query = query.Where(x => string.Compare(x.StudyDate, from) >= 0);
        }

        if (to.Length > 0)
        {
            query = query.Where(x => string.Compare(x.StudyDate, to) <= 0);
        }

        return query;
    }

    // ------------------------------------------------------------------ helpers

    private static string LikePattern(string value, bool fuzzy)
    {
        if (value.Contains('*') || value.Contains('?'))
        {
            return EscapeLike(value).Replace('*', '%').Replace('?', '_');
        }

        var escaped = EscapeLike(value);
        return fuzzy ? $"%{escaped}%" : escaped;
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static int NormalizeLimit(int limit) =>
        Math.Clamp(limit <= 0 ? DicomWebQuery.DefaultLimit : limit, 1, DicomWebQuery.MaxLimit);

    private static string? Pick(string? incoming, string? existing) =>
        string.IsNullOrWhiteSpace(incoming) ? existing : incoming;

    private string GetAbsolutePath(InstanceRecord instance)
    {
        var relative = instance.FilePath?.Replace('/', Path.DirectorySeparatorChar)
            ?? throw new DicomProcessingException(
                StatusCodes.Status500InternalServerError,
                $"Instance '{instance.SopInstanceUid}' has no file path in the index.");

        var path = Path.GetFullPath(Path.Combine(_filesRoot, relative));
        if (!path.StartsWith(_filesRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new DicomProcessingException(
                StatusCodes.Status500InternalServerError,
                $"Instance '{instance.SopInstanceUid}' points outside the storage root.");
        }

        return path;
    }

    private static void Copy(InstanceRecord source, InstanceEntity target, DateTime now)
    {
        target.SeriesInstanceUid = source.SeriesInstanceUid;
        target.StudyInstanceUid = source.StudyInstanceUid;
        target.SopClassUid = source.SopClassUid;
        target.InstanceNumber = source.InstanceNumber;
        target.TransferSyntaxUid = source.TransferSyntaxUid;
        target.Rows = source.Rows;
        target.Columns = source.Columns;
        target.NumberOfFrames = source.NumberOfFrames;
        target.BitsAllocated = source.BitsAllocated;
        target.PhotometricInterpretation = source.PhotometricInterpretation;
        target.FilePath = source.FilePath ?? string.Empty;
        target.FileSize = source.FileSize;
        target.UpdatedAt = now;
    }

    private static StudyRecord ToRecord(StudyEntity entity) => new()
    {
        StudyInstanceUid = entity.StudyInstanceUid,
        PatientId = entity.PatientId,
        PatientName = entity.PatientName,
        PatientBirthDate = entity.PatientBirthDate,
        PatientSex = entity.PatientSex,
        StudyDate = entity.StudyDate,
        StudyTime = entity.StudyTime,
        AccessionNumber = entity.AccessionNumber,
        StudyId = entity.StudyId,
        StudyDescription = entity.StudyDescription,
        ModalitiesInStudy = entity.ModalitiesInStudy,
        ReferringPhysicianName = entity.ReferringPhysicianName,
        InstitutionName = entity.InstitutionName,
        NumSeries = entity.NumSeries,
        NumInstances = entity.NumInstances,
        CreatedAt = entity.CreatedAt,
        UpdatedAt = entity.UpdatedAt
    };

    private static SeriesRecord ToRecord(SeriesEntity entity) => new()
    {
        SeriesInstanceUid = entity.SeriesInstanceUid,
        StudyInstanceUid = entity.StudyInstanceUid,
        SeriesNumber = entity.SeriesNumber,
        SeriesDescription = entity.SeriesDescription,
        Modality = entity.Modality,
        BodyPartExamined = entity.BodyPartExamined,
        NumInstances = entity.NumInstances,
        CreatedAt = entity.CreatedAt
    };

    private static InstanceRecord ToRecord(InstanceEntity entity) => new()
    {
        SopInstanceUid = entity.SopInstanceUid,
        SeriesInstanceUid = entity.SeriesInstanceUid,
        StudyInstanceUid = entity.StudyInstanceUid,
        SopClassUid = entity.SopClassUid,
        InstanceNumber = entity.InstanceNumber,
        TransferSyntaxUid = entity.TransferSyntaxUid,
        Rows = entity.Rows,
        Columns = entity.Columns,
        NumberOfFrames = entity.NumberOfFrames,
        BitsAllocated = entity.BitsAllocated,
        PhotometricInterpretation = entity.PhotometricInterpretation,
        FilePath = entity.FilePath,
        FileSize = entity.FileSize,
        CreatedAt = entity.CreatedAt
    };

    private static string RequireUid(DicomDataset dataset, DicomTag tag)
    {
        if (!dataset.TryGetSingleValue(tag, out string value) || string.IsNullOrWhiteSpace(value))
        {
            throw new DicomProcessingException(
                StatusCodes.Status400BadRequest,
                $"Dataset is missing required attribute {tag.DictionaryEntry.Keyword}.");
        }

        return SafeUid(value);
    }

    private static string SafeUid(string uid)
    {
        var trimmed = uid.Trim();
        if (trimmed.Length == 0 || trimmed.Length > 64 ||
            trimmed.Any(c => !char.IsAsciiDigit(c) && c != '.'))
        {
            throw new DicomProcessingException(
                StatusCodes.Status400BadRequest,
                $"'{uid}' is not a valid DICOM UID.");
        }

        return trimmed;
    }
}
