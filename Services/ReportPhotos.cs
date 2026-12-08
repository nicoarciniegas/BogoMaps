using System.Text.Json;
using System.Text.RegularExpressions;
using BogoMaps.Models;

namespace BogoMaps.Services;

/// <summary>
/// Fotos de los reportes (hasta 3). En el celular se guardan comprimidas y sin metadatos; al publicar se suben a
/// Cloudinary con un nombre derivado del ID del reporte (bogomaps/&lt;id&gt;_1..3), así que no hace falta guardar nada
/// nuevo en Firestore ni cambiar sus reglas. Quien abre un reporte de la comunidad consulta esas tres direcciones.
/// El preset de subida es sin firma (no hay secretos en la app), solo acepta imágenes y no permite reemplazar fotos.
/// </summary>
public static partial class ReportPhotos
{
    public const int Max = 3;
    private const string Cloud = "pe3modec";
    private const string Preset = "bogomaps_unsigned";
    private const string Folder = "bogomaps";
    private static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(45) };
    private static readonly Dictionary<string, IReadOnlyList<string>> remote = new();
    private static readonly Regex SafeId = new("^[A-Za-z0-9_-]{6,64}$", RegexOptions.Compiled);

    public static string Url(string reportId, int number, int width = 1280) =>
        $"https://res.cloudinary.com/{Cloud}/image/upload/c_limit,w_{width},f_jpg,q_auto/{Folder}/{reportId}_{number}";

    /// <summary>Fotos guardadas en este celular (o direcciones ya conocidas) que siguen disponibles.</summary>
    public static IReadOnlyList<string> Local(PedestrianReport? report) =>
        report == null ? [] : report.AllPhotos.Where(p => p.StartsWith("https://", StringComparison.Ordinal) || File.Exists(p)).Take(Max).ToList();

    /// <summary>Fotos para mostrar: las locales si existen; si no, las publicadas en Cloudinary (solo reportes de la comunidad).</summary>
    public static async Task<IReadOnlyList<string>> ForDisplayAsync(PedestrianReport report)
    {
        var local = Local(report);
        if (local.Count > 0 || !report.IsShared || report.IsDemo || !SafeId.IsMatch(report.Id)) return local;
        lock (remote) if (remote.TryGetValue(report.Id, out var known)) return known;
        var checks = Enumerable.Range(1, Max).Select(async number =>
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Head, Url(report.Id, number));
                using var response = await http.SendAsync(request);
                return response.IsSuccessStatusCode ? Url(report.Id, number) : null;
            }
            catch (Exception) { return null; }
        });
        var found = (await Task.WhenAll(checks)).OfType<string>().ToList();
        lock (remote) remote[report.Id] = found;
        return found;
    }

    /// <summary>Sube las fotos de un reporte. Devuelve cuántas quedaron publicadas (una foto ya subida cuenta como publicada).</summary>
    public static async Task<int> UploadAsync(string reportId, IReadOnlyList<string> paths)
    {
        if (!SafeId.IsMatch(reportId)) return 0;
        var uploaded = 0;
        for (var i = 0; i < Math.Min(paths.Count, Max); i++)
        {
            try
            {
                using var form = new MultipartFormDataContent
                {
                    { new StringContent(Preset), "upload_preset" },
                    { new StringContent($"{Folder}/{reportId}_{i + 1}"), "public_id" },
                    { new ByteArrayContent(await File.ReadAllBytesAsync(paths[i])), "file", "foto.jpg" },
                };
                using var response = await http.PostAsync($"https://api.cloudinary.com/v1_1/{Cloud}/image/upload", form);
                if (!response.IsSuccessStatusCode) continue;
                using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
                if (json.RootElement.TryGetProperty("public_id", out _)) uploaded++;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException) { }
        }
        lock (remote) remote.Remove(reportId);
        return uploaded;
    }

    /// <summary>
    /// Copia la foto elegida a <paramref name="destination"/> como JPG de máximo 1280 px, con la orientación corregida
    /// y sin metadatos (EXIF: ubicación GPS, modelo del celular, fecha).
    /// </summary>
    public static Task CompressAsync(string source, string destination) =>
#if ANDROID
        Platforms.Android.PhotoCompressor.CompressAsync(source, destination, 1280, 80);
#else
        Task.Run(() => File.Copy(source, destination, true));
#endif
}
