using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GoodTrack.API.Migrations
{
    /// <inheritdoc />
    public partial class HiddenEtsyListings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "hidden_etsy_listings",
                columns: table => new
                {
                    seller_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    listing_id = table.Column<long>(type: "bigint", nullable: false),
                    product_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_hidden_etsy_listings", x => new { x.seller_id, x.listing_id });
                    table.ForeignKey(
                        name: "fk_hidden_etsy_listings_users_seller_id",
                        column: x => x.seller_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Uygulama tablolarına Supabase'in genel API'sinden erişilemez (bkz. LockDownTablesAndRedactAudit).
            migrationBuilder.Sql("ALTER TABLE hidden_etsy_listings ENABLE ROW LEVEL SECURITY;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hidden_etsy_listings");
        }
    }
}
