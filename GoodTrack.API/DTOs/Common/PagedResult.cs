using System.Collections.Generic;

namespace GoodTrack.API.DTOs.Common;

/// <summary>Sayfalanmış liste yanıtı.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);
