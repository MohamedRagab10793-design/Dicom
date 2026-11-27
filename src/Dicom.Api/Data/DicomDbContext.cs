using Dicom.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Dicom.Api.Data;

/// <summary>EF Core context for the DICOM metadata index (PostgreSQL).</summary>
public sealed class DicomDbContext : DbContext
{
    public DicomDbContext(DbContextOptions<DicomDbContext> options) : base(options)
    {
    }

    public DbSet<StudyEntity> Studies => Set<StudyEntity>();
    public DbSet<SeriesEntity> Series => Set<SeriesEntity>();
    public DbSet<InstanceEntity> Instances => Set<InstanceEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StudyEntity>(entity =>
        {
            entity.HasKey(x => x.StudyInstanceUid);
            entity.Property(x => x.StudyInstanceUid).HasMaxLength(64).ValueGeneratedNever();
            entity.Property(x => x.PatientId).HasMaxLength(64);
            entity.Property(x => x.PatientName).HasMaxLength(256);
            entity.Property(x => x.PatientBirthDate).HasMaxLength(8);
            entity.Property(x => x.PatientSex).HasMaxLength(16);
            entity.Property(x => x.StudyDate).HasMaxLength(8);
            entity.Property(x => x.StudyTime).HasMaxLength(32);
            entity.Property(x => x.AccessionNumber).HasMaxLength(64);
            entity.Property(x => x.StudyId).HasMaxLength(32);
            entity.Property(x => x.StudyDescription).HasMaxLength(512);
            entity.Property(x => x.ModalitiesInStudy).HasMaxLength(128);
            entity.Property(x => x.ReferringPhysicianName).HasMaxLength(256);
            entity.Property(x => x.InstitutionName).HasMaxLength(256);

            entity.HasIndex(x => x.PatientId);
            entity.HasIndex(x => x.PatientName);
            entity.HasIndex(x => x.StudyDate);
            entity.HasIndex(x => x.AccessionNumber);
        });

        modelBuilder.Entity<SeriesEntity>(entity =>
        {
            entity.HasKey(x => x.SeriesInstanceUid);
            entity.Property(x => x.SeriesInstanceUid).HasMaxLength(64).ValueGeneratedNever();
            entity.Property(x => x.StudyInstanceUid).HasMaxLength(64).IsRequired();
            entity.Property(x => x.SeriesDescription).HasMaxLength(512);
            entity.Property(x => x.Modality).HasMaxLength(16);
            entity.Property(x => x.BodyPartExamined).HasMaxLength(64);

            entity.HasIndex(x => x.StudyInstanceUid);
            entity.HasIndex(x => x.Modality);

            entity.HasOne(x => x.Study)
                .WithMany(x => x.Series)
                .HasForeignKey(x => x.StudyInstanceUid)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InstanceEntity>(entity =>
        {
            entity.HasKey(x => x.SopInstanceUid);
            entity.Property(x => x.SopInstanceUid).HasMaxLength(64).ValueGeneratedNever();
            entity.Property(x => x.SeriesInstanceUid).HasMaxLength(64).IsRequired();
            entity.Property(x => x.StudyInstanceUid).HasMaxLength(64).IsRequired();
            entity.Property(x => x.SopClassUid).HasMaxLength(64);
            entity.Property(x => x.TransferSyntaxUid).HasMaxLength(64);
            entity.Property(x => x.PhotometricInterpretation).HasMaxLength(16);
            entity.Property(x => x.FilePath).HasMaxLength(768).IsRequired();

            entity.HasIndex(x => x.SeriesInstanceUid);
            entity.HasIndex(x => x.StudyInstanceUid);

            entity.HasOne(x => x.Series)
                .WithMany(x => x.Instances)
                .HasForeignKey(x => x.SeriesInstanceUid)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
