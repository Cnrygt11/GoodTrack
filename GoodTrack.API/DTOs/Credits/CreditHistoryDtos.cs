using System;

namespace GoodTrack.API.DTOs.Credits;

/// <summary>Kullanım geçmişi satırı.</summary>
public sealed record CreditUsageDto(
    long Id, string Type, int Amount, int BalanceAfter, string? OrderCode, long? EtsyReceiptId, string? Plan, DateTime CreatedAt);

/// <summary>Ödeme geçmişi satırı. PeriodEnd null ise satın alınan kredi süresizdir.</summary>
public sealed record CreditPaymentDto(
    long Id, string Type, int Credits, string? Plan, decimal Price, bool IsTestPayment,
    DateTime PeriodStart, DateTime? PeriodEnd, DateTime CreatedAt);
