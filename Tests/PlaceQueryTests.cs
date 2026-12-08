using System.Text.Json;
using BogoMaps.Services;

internal static class PlaceQueryTests
{
    public static void Run()
    {
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        Check(PlaceQuery.Normalize("Cra 7 # 72-41") == "carrera 7 72-41", "Abbreviation and number sign");
        Check(PlaceQuery.Normalize("cl 26 con cra 30") == "calle 26 30", "Intersection with 'con'");
        Check(PlaceQuery.Normalize("Carrera 7 y Calle 72") == "carrera 7 72", "Intersection with 'y'");
        Check(PlaceQuery.Normalize("AK68 No. 24") == "avenida carrera 68 24", "Glued abbreviation and 'No.'");
        Check(PlaceQuery.Normalize("Parke Simón Bolíbar") == "parque simon bolivar", "Common typos and accents");
        Check(PlaceQuery.Normalize("Kennedy") == "kennedy", "Proper names must stay untouched");
        Check(PlaceQuery.Normalize("plaza de toros y museo") == "plaza de toros y museo", "'y' between words is not an intersection");
        Check(PlaceQuery.CleanSubtitle("Avenida Calle 63, Barrios Unidos, 111221 Bogotá ciudad, RAP (Especial) Central, Colombia", "Complejo")
            == "Avenida Calle 63, Barrios Unidos, Bogotá", "Subtitle without postal code or region noise");
        Check(PlaceQuery.CleanSubtitle("Bogotá, Bogotá, D.C., Colombia", "Parque") == "Bogotá", "Repeated city collapses");
        var json = JsonDocument.Parse("""
            {"results":[
              {"address_line1":"Museo del Oro","address_line2":"Calle 16, Santa Fé, 110321 Bogotá ciudad, DC, Colombia","lat":4.6018,"lon":-74.0719},
              {"address_line1":"Museo del Oro","address_line2":"TransMilenio, La Candelaria, Colombia","lat":4.6020,"lon":-74.0722},
              {"address_line1":"Fuera","address_line2":"Medellín","lat":6.24,"lon":-75.58}]}
            """).RootElement;
        var parsed = PlaceQuery.Parse(json);
        Check(parsed.Count == 2 && parsed[0].Subtitle == "Calle 16, Santa Fé, Bogotá", "Parse keeps Bogotá results with clean subtitles");
        Check(PlaceQuery.Merge(parsed, []).Count == 1, "Same place twice must be merged");
        Console.WriteLine("PASS: place search: abbreviations, intersections, typos, subtitles, parsing and duplicates.");
    }
}
