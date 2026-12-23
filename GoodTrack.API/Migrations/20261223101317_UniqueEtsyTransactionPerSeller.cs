using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GoodTrack.API.Migrations
{
    /// <inheritdoc />
    public partial class UniqueEtsyTransactionPerSeller : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_products_seller_id_etsy_transaction_id",
                table: "products");

            // Geçmişte çift oluşmuş siparişler unique index'i engeller. Hiçbir sipariş silinmez: ilk sipariş
            // Etsy transaction numarasını korur, sonrakilerde yalnız bu numara boşaltılır (receipt no kalır).
            migrationBuilder.Sql(@"
                UPDATE products SET etsy_transaction_id = NULL
                WHERE id IN (
                    SELECT id FROM (
                        SELECT id, row_number() OVER (
                            PARTITION BY seller_id, etsy_transaction_id ORDER BY created_at, id) AS n
                        FROM products
                        WHERE etsy_transaction_id IS NOT NULL) d
                    WHERE d.n > 1);");

            migrationBuilder.CreateIndex(
                name: "ix_products_seller_id_etsy_transaction_id",
                table: "products",
                columns: new[] { "seller_id", "etsy_transaction_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_products_seller_id_etsy_transaction_id",
                table: "products");

            migrationBuilder.CreateIndex(
                name: "ix_products_seller_id_etsy_transaction_id",
                table: "products",
                columns: new[] { "seller_id", "etsy_transaction_id" });
        }
    }
}
