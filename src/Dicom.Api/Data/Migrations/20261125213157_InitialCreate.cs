using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dicom.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "studies",
                columns: table => new
                {
                    study_instance_uid = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    patient_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    patient_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    patient_birth_date = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    patient_sex = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    study_date = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    study_time = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    accession_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    study_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    study_description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    modalities_in_study = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    referring_physician_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    institution_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    num_series = table.Column<int>(type: "integer", nullable: false),
                    num_instances = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_studies", x => x.study_instance_uid);
                });

            migrationBuilder.CreateTable(
                name: "series",
                columns: table => new
                {
                    series_instance_uid = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    study_instance_uid = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    series_number = table.Column<int>(type: "integer", nullable: true),
                    series_description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    modality = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    body_part_examined = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    num_instances = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_series", x => x.series_instance_uid);
                    table.ForeignKey(
                        name: "fk_series_studies_study_instance_uid",
                        column: x => x.study_instance_uid,
                        principalTable: "studies",
                        principalColumn: "study_instance_uid",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "instances",
                columns: table => new
                {
                    sop_instance_uid = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    series_instance_uid = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    study_instance_uid = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sop_class_uid = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    instance_number = table.Column<int>(type: "integer", nullable: true),
                    transfer_syntax_uid = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    rows = table.Column<int>(type: "integer", nullable: true),
                    columns = table.Column<int>(type: "integer", nullable: true),
                    number_of_frames = table.Column<int>(type: "integer", nullable: true),
                    bits_allocated = table.Column<int>(type: "integer", nullable: true),
                    photometric_interpretation = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    file_path = table.Column<string>(type: "character varying(768)", maxLength: 768, nullable: false),
                    file_size = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_instances", x => x.sop_instance_uid);
                    table.ForeignKey(
                        name: "fk_instances_series_series_instance_uid",
                        column: x => x.series_instance_uid,
                        principalTable: "series",
                        principalColumn: "series_instance_uid",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_instances_series_instance_uid",
                table: "instances",
                column: "series_instance_uid");

            migrationBuilder.CreateIndex(
                name: "ix_instances_study_instance_uid",
                table: "instances",
                column: "study_instance_uid");

            migrationBuilder.CreateIndex(
                name: "ix_series_modality",
                table: "series",
                column: "modality");

            migrationBuilder.CreateIndex(
                name: "ix_series_study_instance_uid",
                table: "series",
                column: "study_instance_uid");

            migrationBuilder.CreateIndex(
                name: "ix_studies_accession_number",
                table: "studies",
                column: "accession_number");

            migrationBuilder.CreateIndex(
                name: "ix_studies_patient_id",
                table: "studies",
                column: "patient_id");

            migrationBuilder.CreateIndex(
                name: "ix_studies_patient_name",
                table: "studies",
                column: "patient_name");

            migrationBuilder.CreateIndex(
                name: "ix_studies_study_date",
                table: "studies",
                column: "study_date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "instances");

            migrationBuilder.DropTable(
                name: "series");

            migrationBuilder.DropTable(
                name: "studies");
        }
    }
}
