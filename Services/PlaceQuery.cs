using System.Text.Json;
using System.Text.RegularExpressions;

namespace BogoMaps.Services;

public sealed record PlaceSuggestion(string Title, string Subtitle, double Latitude, double Longitude);

/// <summary>
/// Lógica pura de la búsqueda de lugares (sin red ni MAUI, para poder probarla): prepara lo que escribe el usuario
/// para el geocodificador y convierte la respuesta de Geoapify en sugerencias cortas y sin repetidos.
/// </summary>
public static class PlaceQuery
{
    // Abreviaturas colombianas de nomenclatura vial.
    private static readonly Dictionary<string, string> Abbreviations = new()
    {
        ["cl"] = "calle", ["cll"] = "calle", ["clle"] = "calle",
        ["cra"] = "carrera", ["cr"] = "carrera", ["kr"] = "carrera", ["kra"] = "carrera", ["carr"] = "carrera", ["crr"] = "carrera",
        ["ak"] = "avenida carrera", ["ac"] = "avenida calle",
        ["av"] = "avenida", ["avda"] = "avenida", ["avd"] = "avenida",
        ["dg"] = "diagonal", ["diag"] = "diagonal",
        ["tv"] = "transversal", ["tr"] = "transversal", ["trans"] = "transversal", ["transv"] = "transversal",
    };

    // Errores frecuentes que el geocodificador no corrige solo (se probó con Geoapify: "parke" o "bolibar" no devuelven nada).
    private static readonly Dictionary<string, string> CommonFixes = new()
    {
        ["parke"] = "parque", ["parqe"] = "parque", ["parq"] = "parque",
        ["sentro"] = "centro", ["comersial"] = "comercial", ["comercal"] = "comercial",
        ["unibersidad"] = "universidad", ["universida"] = "universidad", ["nasional"] = "nacional",
        ["bolibar"] = "bolivar", ["plasa"] = "plaza", ["abenida"] = "avenida", ["avenia"] = "avenida",
        ["iglecia"] = "iglesia", ["estasion"] = "estacion", ["ospital"] = "hospital",
        ["colejio"] = "colegio", ["bibloteca"] = "biblioteca", ["musseo"] = "museo",
    };

    private static readonly Regex NumberSign = new(@"(#|\bn[°º]\.?|\bno\.|\bnum\.?)(?=\s*\d)|#", RegexOptions.Compiled);
    private static readonly Regex GluedType = new(@"^(cl|cll|cra|cr|kr|kra|ak|ac|dg|tv|av)(\d.*)$", RegexOptions.Compiled);
    private static readonly Regex Intersection = new(
        @"(\d+\s?[a-z]?(?:\s?bis)?)\s+(?:con|y|&|x)\s+(?:(?:avenida\s+)?(?:calle|carrera|diagonal|transversal|avenida)\s+)?(?=\d)", RegexOptions.Compiled);
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex PostalCode = new(@"^\d{5,6}\s*", RegexOptions.Compiled);
    private static readonly string[] NoiseParts = ["colombia", "rap (especial) central", "upzs de bogota", "dc", "d.c.", "cu", "bogota, d.c."];

    /// <summary>"Cra 7 # 72-41" → "carrera 7 72-41"; "cl 26 con cra 30" → "calle 26 30"; "parke simon bolibar" → "parque simon bolivar".</summary>
    public static string Normalize(string query)
    {
        var text = NumberSign.Replace(TextMatch.Fold(query), " ");
        var words = Spaces.Split(text.Trim()).Where(w => w.Length > 0).Select(word =>
        {
            var bare = word.TrimEnd('.');
            if (Abbreviations.TryGetValue(bare, out var full)) return full;
            if (GluedType.Match(bare) is { Success: true } glued) return $"{Abbreviations[glued.Groups[1].Value]} {glued.Groups[2].Value}";
            return CommonFixes.GetValueOrDefault(bare, word);
        });
        text = Intersection.Replace(string.Join(' ', words), "$1 ");
        return Spaces.Replace(text, " ").Trim();
    }

    /// <summary>"Avenida Calle 63, Barrios Unidos, 111221 Bogotá ciudad, RAP (Especial) Central, Colombia" → "Avenida Calle 63, Barrios Unidos, Bogotá".</summary>
    public static string CleanSubtitle(string addressLine2, string title)
    {
        var parts = new List<string>();
        foreach (var raw in addressLine2.Split(','))
        {
            var part = PostalCode.Replace(raw.Trim(), "");
            var folded = TextMatch.Fold(part);
            if (part.Length == 0 || NoiseParts.Contains(folded) || folded == TextMatch.Fold(title)) continue;
            if (folded is "bogota ciudad" or "bogota" or "bogota, dc") part = "Bogotá";
            if (!parts.Any(p => TextMatch.Fold(p) == TextMatch.Fold(part))) parts.Add(part);
        }
        if (!parts.Contains("Bogotá")) parts.Add("Bogotá");
        return string.Join(", ", parts);
    }

    /// <summary>Lee la respuesta de Geoapify (format=json) y descarta lo que esté fuera de Bogotá.</summary>
    public static List<PlaceSuggestion> Parse(JsonElement root)
    {
        var results = new List<PlaceSuggestion>();
        if (!root.TryGetProperty("results", out var items) || items.ValueKind != JsonValueKind.Array) return results;
        foreach (var item in items.EnumerateArray())
        {
            string S(string key) => item.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            if (!item.TryGetProperty("lat", out var latValue) || !item.TryGetProperty("lon", out var lonValue)) continue;
            double lat = latValue.GetDouble(), lon = lonValue.GetDouble();
            if (lat is < 3.7 or > 4.9 || lon is < -74.6 or > -73.9) continue;
            var title = S("address_line1").Length > 0 ? S("address_line1") : S("name");
            if (title.Length == 0) continue;
            results.Add(new PlaceSuggestion(title, CleanSubtitle(S("address_line2"), title), lat, lon));
        }
        return results;
    }

    /// <summary>Une listas sin repetir el mismo lugar (mismo nombre a menos de ~1,5 km).</summary>
    public static List<PlaceSuggestion> Merge(IEnumerable<PlaceSuggestion> first, IEnumerable<PlaceSuggestion> second, int limit = 5)
    {
        var merged = new List<PlaceSuggestion>();
        foreach (var place in first.Concat(second))
        {
            var duplicate = merged.Any(m => TextMatch.Fold(m.Title) == TextMatch.Fold(place.Title)
                && Math.Abs(m.Latitude - place.Latitude) < 0.0135 && Math.Abs(m.Longitude - place.Longitude) < 0.0135);
            if (!duplicate) merged.Add(place);
            if (merged.Count == limit) break;
        }
        return merged;
    }
}
