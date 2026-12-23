using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GoodTrack.API.Migrations
{
    /// <inheritdoc />
    public partial class SeparatePurchasedCredits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "purchased_credits",
                table: "user_credits",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "paid_with_purchased_credit",
                table: "products",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Eski tek bakiyede satın alınan kredi ayırt edilemiyor: planın aylık kredisini aşan
            // kısım satın alınmış sayılır, böylece hiçbir kullanıcının bakiyesi azalmaz.
            migrationBuilder.Sql(@"
                UPDATE user_credits
                SET purchased_credits = GREATEST(0, credits - CASE lower(plan)
                    WHEN 'pro' THEN 150
                    WHEN 'enterprise' THEN 500
                    ELSE 5 END);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "purchased_credits",
                table: "user_credits");

            migrationBuilder.DropColumn(
                name: "paid_with_purchased_credit",
                table: "products");
        }
    }
}
