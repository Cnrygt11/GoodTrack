namespace GoodTrack.API.Constants;

/// <summary>
/// Defines the credit costs for various operations in the system.
/// </summary>
public static class CreditCost
{
    /// <summary>
    /// Credit cost for creating a single production order.
    /// </summary>
    public const int OrderCreation = 1;

    /// <summary>
    /// Highest balance that adding credits may reach. Far below the integer limit, so refunds always fit.
    /// </summary>
    public const int MaxBalance = 1_000_000_000;
}
