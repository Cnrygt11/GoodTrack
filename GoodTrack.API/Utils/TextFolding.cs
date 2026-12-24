using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace GoodTrack.API.Utils;

public static class TextFolding
{
    /// <summary>Aramada büyük-küçük harf ve aksan farkını yok sayar: "İSTANBUL", "istanbul" ve "ıstanbul" aynıdır.</summary>
    public static string Fold(string text)
    {
        var letters = text
            .Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
        return string.Concat(letters).ToLowerInvariant().Replace('ı', 'i');
    }

    /// <summary>Alanlardan herhangi biri, <see cref="Fold"/> ile hazırlanmış aranan metni içeriyor mu?</summary>
    public static bool AnyContains(IEnumerable<string?> fields, string foldedSearch)
        => fields.Any(field => !string.IsNullOrEmpty(field) && Fold(field).Contains(foldedSearch, StringComparison.Ordinal));
}
