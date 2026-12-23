namespace GoodTrack.API.Constants;

/// <summary>
/// Kredi hareketi türleri. İstemcideki karşılıkları client-app-redesign/src/types/api.ts içindeki
/// CreditTransactionType'tır; ekleme ve ad değişikliği iki tarafta birden yapılmalıdır.
/// </summary>
public static class CreditTransactionType
{
    /// <summary>Hesap açılışında verilen Free plan kredisi.</summary>
    public const string Welcome = "welcome";
    public const string Order = "order";
    public const string Refund = "refund";

    /// <summary>İptal edilen siparişin kredisi, plan dönemi bittiği için geri verilmedi.</summary>
    public const string RefundExpired = "refund_expired";
    public const string Package = "package";
    public const string Plan = "plan";
    public const string PlanAssigned = "plan_assigned";
    public const string Renewal = "renewal";
    public const string Grant = "grant";
}
