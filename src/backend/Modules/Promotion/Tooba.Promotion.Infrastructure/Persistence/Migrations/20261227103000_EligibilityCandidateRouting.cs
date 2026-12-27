using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>نسخه‌های قبلی تا زمان اثبات شرط لازم در مسیر عمومی می‌مانند.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261227103000_EligibilityCandidateRouting")]
public sealed class EligibilityCandidateRouting : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<bool>(
            name: "requires_purchase_key", schema: "promotion", table: "eligibility_headers",
            type: "boolean", nullable: false, defaultValue: false);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(
            name: "requires_purchase_key", schema: "promotion", table: "eligibility_headers");
}
