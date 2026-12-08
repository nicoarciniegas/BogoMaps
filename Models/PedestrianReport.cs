using System.Text.Json.Serialization;

namespace BogoMaps.Models;

public sealed class PedestrianReport
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Category { get; set; } = "Aceras";
    public string Description { get; set; } = "";
    public string Address { get; set; } = "";
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string Severity { get; set; } = "Moderado";
    public string Lighting { get; set; } = "Sin evaluar";
    public string Pavement { get; set; } = "Sin evaluar";
    public string Accessibility { get; set; } = "Sin evaluar";
    public string Noise { get; set; } = "Sin evaluar";
    // Flujo de personas (propuesta de valor del Canvas). Opcional: los reportes anteriores no lo tienen.
    public string Flow { get; set; } = "Sin evaluar";
    // Foto única de versiones anteriores; se conserva para leer reportes guardados antes de permitir varias.
    public string? Photo { get; set; }
    // Hasta 3 fotos: rutas locales (comprimidas y sin metadatos) o direcciones https de Cloudinary.
    public List<string> Photos { get; set; } = [];
    [JsonIgnore] public IReadOnlyList<string> AllPhotos => Photos.Count > 0 ? Photos : Photo != null ? [Photo] : [];
    public bool IsShared { get; set; }
    public string? OwnerId { get; set; }
    public bool IsDemo { get; set; }
    public bool Anonymous { get; set; }
    public bool Saved { get; set; }
    public bool Confirmed { get; set; }
    public bool Resolved { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ConfirmedAt { get; set; }
    public string Summary => $"{Category} · {Severity} · {(Resolved ? "Solucionado" : "Activo")}";
}
