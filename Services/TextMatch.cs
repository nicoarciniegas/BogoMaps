using System.Globalization;
using System.Text;

namespace BogoMaps.Services;

/// <summary>
/// Búsqueda tolerante para los reportes: ignora mayúsculas y tildes y acepta pequeños errores de escritura
/// ("iluminasion" encuentra "iluminación", "ranpa" encuentra "rampa").
/// </summary>
public static class TextMatch
{
    public static string Fold(string text) => new string(text.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant();

    /// <summary>true si cada palabra buscada aparece en el texto (completa, como parte de una palabra o con pocos errores).</summary>
    public static bool Matches(string query, string text)
    {
        var words = Words(query);
        if (words.Length == 0) return true;
        var folded = Fold(text);
        var targets = Words(text);
        return words.All(w => folded.Contains(w) || targets.Any(t => Close(w, t)));
    }

    private static string[] Words(string text) =>
        Fold(text).Split((char[])[' ', ',', '.', '#', '-', '/', ';', ':', '(', ')'], StringSplitOptions.RemoveEmptyEntries);

    // Palabras cortas deben coincidir exactamente; de 4 a 6 letras se acepta 1 error; de 7 o más, 2 errores.
    private static bool Close(string word, string target)
    {
        if (word.Length < 4) return false;
        var allowed = word.Length >= 7 ? 2 : 1;
        // También compara con el inicio de la palabra destino, para que "ilumin" encuentre "iluminacion".
        var candidate = target.Length > word.Length + allowed ? target[..(word.Length)] : target;
        return Math.Abs(candidate.Length - word.Length) <= allowed && Distance(word, candidate) <= allowed;
    }

    private static int Distance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) previous[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }
}
