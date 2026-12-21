using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Offer.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Offer.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// S11: independent sale/gift capability facts on the existing Offer identity. Legacy rows keep
    /// sale capability and receive no gift capability; no price or stock is fabricated.
    /// </summary>
    [DbContext(typeof(OfferDbContext))]
    [Migration("20261221124500_AddOfferGiftCapability")]
    public partial class AddOfferGiftCapability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "sale_capable",
                schema: "offer",
                table: "offers",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "gift_capable",
                schema: "offer",
                table: "offers",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "sale_capable", schema: "offer", table: "offers");
            migrationBuilder.DropColumn(name: "gift_capable", schema: "offer", table: "offers");
        }
    }
}
