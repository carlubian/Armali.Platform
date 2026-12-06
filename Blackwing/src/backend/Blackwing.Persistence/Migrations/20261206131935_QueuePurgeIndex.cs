using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blackwing.Persistence.Migrations;

/// <inheritdoc />
public partial class QueuePurgeIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "ix_images_rejected_at",
            table: "images",
            column: "rejected_at",
            filter: "status = 3");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_images_rejected_at",
            table: "images");
    }
}
