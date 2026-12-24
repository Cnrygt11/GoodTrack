using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GoodTrack.API.Migrations
{
    /// <inheritdoc />
    public partial class UniquePendingConnectionRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Çift bekleyen istek varsa dizin kurulmaz ve hiçbir kayıt değişmez; fazlalık önce elle giderilir.
            migrationBuilder.Sql(@"
                CREATE UNIQUE INDEX ux_connection_requests_pending_pair
                ON connection_requests (LEAST(sender_id, receiver_id), GREATEST(sender_id, receiver_id))
                WHERE status = 'pending';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX ux_connection_requests_pending_pair;");
        }
    }
}
