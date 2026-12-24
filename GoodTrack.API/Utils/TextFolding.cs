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
}
