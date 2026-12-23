using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GoodTrack.API.Migrations
{
    /// <inheritdoc />
    public partial class LockDownTablesAndRedactAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Supabase, public şemadaki tabloları Veri API'si üzerinden sunabilir. RLS açık ve politika yokken
            // API rolleri hiçbir satır görmez. Uygulama tabloların sahibi olarak bağlandığından etkilenmez.
            migrationBuilder.Sql(@"
DO $$
DECLARE t record;
BEGIN
    FOR t IN SELECT tablename FROM pg_tables WHERE schemaname = 'public' AND tableowner = current_user
    LOOP
        EXECUTE format('ALTER TABLE public.%I ENABLE ROW LEVEL SECURITY', t.tablename);
    END LOOP;
END $$;");

            // AuditTrail bu alanları artık yazmıyor; daha önce açık metin yazılmış değerler de kayıtlardan çıkarılır.
            migrationBuilder.Sql(@"
UPDATE audit_logs SET
    old_values = (old_values::jsonb - s.keys)::text,
    new_values = (new_values::jsonb - s.keys)::text
FROM (SELECT ARRAY[
    'PasswordHash', 'VerificationToken', 'RefreshToken', 'Email', 'PhoneNumber', 'FirstName', 'LastName',
    'Address', 'CustomerName', 'ShippingAddress', 'AccessToken', 'ApiKeySharedSecret',
    'WebhookSigningSecret', 'CodeVerifier'] AS keys) s
WHERE old_values::jsonb ?| s.keys OR new_values::jsonb ?| s.keys;");

            migrationBuilder.Sql(
                "DELETE FROM audit_logs WHERE entity_name IN ('data_protection_keys', 'DataProtectionKeys', 'etsy_oauth_states');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Bilerek boş: silinen gizli veriler geri getirilemez, satır güvenliğini kapatmak da istenmez.
        }
    }
}
