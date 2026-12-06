using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Blackwing.Persistence.Migrations;

/// <inheritdoc />
public partial class ImagesAndTags : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateSequence(
            name: "image_queue_seq");

        migrationBuilder.CreateTable(
            name: "images",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                owner_id = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<short>(type: "smallint", nullable: false),
                original_file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                content_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                extension = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                size_bytes = table.Column<long>(type: "bigint", nullable: false),
                width = table.Column<int>(type: "integer", nullable: true),
                height = table.Column<int>(type: "integer", nullable: true),
                sha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                captured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                effective_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, computedColumnSql: "coalesce(captured_at, uploaded_at)", stored: true),
                validated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                rejected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                failure_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                queue_seq = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('image_queue_seq')")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_images", x => x.id);
                table.UniqueConstraint("ak_images_id_owner_id", x => new { x.id, x.owner_id });
                table.CheckConstraint("ck_images_sha256_length", "octet_length(sha256) = 32");
                table.CheckConstraint("ck_images_size_bytes", "size_bytes >= 0");
                table.CheckConstraint("ck_images_status", "status BETWEEN 0 AND 4");
                table.ForeignKey(
                    name: "fk_images_users_owner_id",
                    column: x => x.owner_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "tags",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                owner_id = table.Column<int>(type: "integer", nullable: false),
                category = table.Column<short>(type: "smallint", nullable: false),
                name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                normalized_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_tags", x => x.id);
                table.UniqueConstraint("ak_tags_id_owner_id", x => new { x.id, x.owner_id });
                table.CheckConstraint("ck_tags_category", "category BETWEEN 0 AND 2");
                table.ForeignKey(
                    name: "fk_tags_users_owner_id",
                    column: x => x.owner_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "upload_jobs",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                image_id = table.Column<Guid>(type: "uuid", nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                available_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_upload_jobs", x => x.id);
                table.ForeignKey(
                    name: "fk_upload_jobs_images_image_id",
                    column: x => x.image_id,
                    principalTable: "images",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "image_tags",
            columns: table => new
            {
                image_id = table.Column<Guid>(type: "uuid", nullable: false),
                tag_id = table.Column<Guid>(type: "uuid", nullable: false),
                owner_id = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_image_tags", x => new { x.image_id, x.tag_id });
                table.ForeignKey(
                    name: "fk_image_tags_images_image_id_owner_id",
                    columns: x => new { x.image_id, x.owner_id },
                    principalTable: "images",
                    principalColumns: new[] { "id", "owner_id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_image_tags_tags_tag_id_owner_id",
                    columns: x => new { x.tag_id, x.owner_id },
                    principalTable: "tags",
                    principalColumns: new[] { "id", "owner_id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "tag_stars",
            columns: table => new
            {
                tag_id = table.Column<Guid>(type: "uuid", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_tag_stars", x => new { x.tag_id, x.day });
                table.ForeignKey(
                    name: "fk_tag_stars_tags_tag_id",
                    column: x => x.tag_id,
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_image_tags_image_id_owner_id",
            table: "image_tags",
            columns: new[] { "image_id", "owner_id" });

        migrationBuilder.CreateIndex(
            name: "ix_image_tags_tag_owner_image",
            table: "image_tags",
            columns: new[] { "tag_id", "owner_id", "image_id" });

        migrationBuilder.CreateIndex(
            name: "ix_images_owner_sha256",
            table: "images",
            columns: new[] { "owner_id", "sha256" });

        migrationBuilder.CreateIndex(
            name: "ix_images_owner_status_effective_at",
            table: "images",
            columns: new[] { "owner_id", "status", "effective_at", "id" },
            descending: new[] { false, false, true, true });

        migrationBuilder.CreateIndex(
            name: "ix_images_owner_status_queue_seq",
            table: "images",
            columns: new[] { "owner_id", "status", "queue_seq" });

        migrationBuilder.CreateIndex(
            name: "ux_tags_owner_category_normalized_name",
            table: "tags",
            columns: new[] { "owner_id", "category", "normalized_name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_upload_jobs_available_at",
            table: "upload_jobs",
            columns: new[] { "available_at", "id" });

        migrationBuilder.CreateIndex(
            name: "ix_upload_jobs_image_id",
            table: "upload_jobs",
            column: "image_id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "image_tags");

        migrationBuilder.DropTable(
            name: "tag_stars");

        migrationBuilder.DropTable(
            name: "upload_jobs");

        migrationBuilder.DropTable(
            name: "tags");

        migrationBuilder.DropTable(
            name: "images");

        migrationBuilder.DropSequence(
            name: "image_queue_seq");
    }
}
