using System.Text.Json;
using BogoMaps.Models;

internal static class ReportPhotosModelTests
{
    public static void Run()
    {
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        var old = JsonSerializer.Deserialize<PedestrianReport>("""{"Id":"abc123","Photo":"/data/foto.jpg"}""")!;
        Check(old.Photos.Count == 0 && old.AllPhotos.SequenceEqual(["/data/foto.jpg"]), "A report saved with a single photo keeps showing it");
        var current = new PedestrianReport { Photos = ["/a.jpg", "/b.jpg"], Photo = "/a.jpg" };
        var json = JsonSerializer.Serialize(current);
        Check(!json.Contains("AllPhotos"), "Computed photo list must not be stored");
        var back = JsonSerializer.Deserialize<PedestrianReport>(json)!;
        Check(back.AllPhotos.SequenceEqual(["/a.jpg", "/b.jpg"]), "Several photos survive a save and reload");
        Check(new PedestrianReport().AllPhotos.Count == 0, "A report without photos has none");
        Console.WriteLine("PASS: report photos: single-photo compatibility, several photos and storage format.");
    }
}
