using System.Text.Json;

namespace BogoMaps.Services;

/// <summary>
/// Sugerencias de lugares y direcciones mientras se escribe, con Geoapify (plan gratuito, datos de OpenStreetMap).
/// Se limita al área de Bogotá y tolera errores: primero normaliza la consulta (abreviaturas y errores comunes, ver
/// <see cref="PlaceQuery"/>), luego usa el autocompletado y, si da pocos resultados, la búsqueda completa, que corrige más.
/// Si no hay clave, red o servicio, devuelve una lista vacía y la búsqueda con el teclado sigue funcionando.
/// </summary>
public static class PlaceSearch
{
    private static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(6) };
    private const string Filter = "filter=rect:-74.25,4.45,-73.98,4.85&bias=proximity:-74.08,4.65&lang=es&format=json";
    private static string? apiKey;

    private static async Task<string?> KeyAsync()
    {
        if (apiKey != null) return apiKey.Length > 0 ? apiKey : null;
        try
        {
            using var stream = await FileSystem.OpenAppPackageFileAsync("places-client.json");
            using var config = await JsonDocument.ParseAsync(stream);
            apiKey = config.RootElement.GetProperty("GeoapifyKey").GetString() ?? "";
        }
        catch (Exception) { apiKey = ""; }
        return apiKey.Length > 0 ? apiKey : null;
    }

    public static async Task<IReadOnlyList<PlaceSuggestion>> SuggestAsync(string query, CancellationToken cancellation)
    {
        var text = PlaceQuery.Normalize(query);
        if (text.Length < 3) return [];
        try
        {
            var found = await RequestAsync("autocomplete", text, 5, cancellation);
            if (found.Count < 2) found = PlaceQuery.Merge(found, await RequestAsync("search", text, 5, cancellation));
            return PlaceQuery.Merge(found, []);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellation.IsCancellationRequested)
        {
            return []; // Sin red o servicio no disponible.
        }
    }

    /// <summary>Mejor coincidencia para una búsqueda confirmada con el teclado (respaldo del geocodificador del celular).</summary>
    public static async Task<PlaceSuggestion?> FindAsync(string query)
    {
        var text = PlaceQuery.Normalize(query);
        if (text.Length < 3) return null;
        try { return (await RequestAsync("search", text, 1, CancellationToken.None)).FirstOrDefault(); }
        catch (Exception) { return null; }
    }

    private static async Task<List<PlaceSuggestion>> RequestAsync(string endpoint, string text, int limit, CancellationToken cancellation)
    {
        if (await KeyAsync() is not { } key) return [];
        var url = $"https://api.geoapify.com/v1/geocode/{endpoint}?text={Uri.EscapeDataString(text)}&limit={limit}&{Filter}&apiKey={key}";
        using var response = await http.GetAsync(url, cancellation);
        if (!response.IsSuccessStatusCode) return [];
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellation), cancellationToken: cancellation);
        return PlaceQuery.Parse(json.RootElement);
    }
}
