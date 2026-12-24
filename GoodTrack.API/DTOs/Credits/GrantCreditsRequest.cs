using System;

namespace GoodTrack.API.DTOs.Credits;

/// <param name="RequestId">Yöneticinin tek ekleme eyleminin kimliği; aynı kimlikle gelen tekrar kredi eklemez.</param>
public sealed record GrantCreditsRequest(int Amount, Guid RequestId);
