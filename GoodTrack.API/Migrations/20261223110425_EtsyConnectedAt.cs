using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GoodTrack.API.Migrations
{
    /// <inheritdoc />
    public partial class EtsyConnectedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "connected_at",
                table: "etsy_connections",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            // Mevcut bağlantıların gerçek tarihi işlem kaydından alınır; kayıt yoksa güncelleme anı kalır.
            migrationBuilder.Sql(@"
UPDATE etsy_connections c SET connected_at = a.added_at
FROM (
    SELECT key_values::jsonb ->> 'UserId' AS user_id, key_values::jsonb ->> 'EtsyShopId' AS shop_id, max(""timestamp"") AS added_at
    FROM audit_logs
    WHERE entity_name = 'etsy_connections' AND action = 'Added'
    GROUP BY 1, 2
) a
WHERE a.user_id = c.user_id AND a.shop_id = c.etsy_shop_id;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "connected_at",
                table: "etsy_connections");
        }
    }
}
