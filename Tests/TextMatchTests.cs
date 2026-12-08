using BogoMaps.Services;

internal static class TextMatchTests
{
    public static void Run()
    {
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        Check(TextMatch.Matches("usaquen", "Calle 164 #9, Usaquén"), "Accents must be ignored");
        Check(TextMatch.Matches("iluminasion", "Falta de iluminación en el parque"), "Two-letter typo in long word must match");
        Check(TextMatch.Matches("ranpa", "No hay rampa en la entrada"), "One-letter typo must match");
        Check(TextMatch.Matches("ilumin", "Iluminación deficiente"), "Prefix must match");
        Check(TextMatch.Matches("calle 72", "Calle 72 # 10-34"), "Several words must match");
        Check(!TextMatch.Matches("rampa", "Andén roto frente a la tienda"), "Unrelated text must not match");
        Check(!TextMatch.Matches("sol", "luz"), "Short words must match exactly");
        Check(!TextMatch.Matches("calle 80", "Calle 72"), "Different numbers must not match");
        Check(TextMatch.Matches("", "cualquier cosa"), "Empty query matches everything");
        Console.WriteLine("PASS: fuzzy search: accents, typos, prefixes, multiple words and non-matches.");
    }
}
