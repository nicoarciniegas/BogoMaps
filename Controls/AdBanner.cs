namespace BogoMaps.Controls;

/// <summary>
/// IDs de bloque de anuncios de AdMob, uno por pantalla para poder comparar su rendimiento en AdMob.
/// Son los bloques reales de la app "BogoMaps" en AdMob (App ID en Platforms/Android/AndroidManifest.xml).
/// Los celulares de desarrollo se registran como dispositivos de prueba en MainApplication para no generar
/// clics inválidos. Nunca toques tus propios anuncios reales en otro dispositivo.
/// </summary>
public static class AdUnits
{
#if DEBUG
    // En compilaciones Debug se usan los IDs oficiales de prueba de Google: el banner siempre aparece al probar.
    private const string TestBanner = "ca-app-pub-3940256099942544/6300978111";
    public const string Explorar = TestBanner;
    public const string Guardados = TestBanner;
    public const string Perfil = TestBanner;
#else
    public const string Explorar = "ca-app-pub-8940563656305995/7595020495";
    public const string Guardados = "ca-app-pub-8940563656305995/2886774249";
    public const string Perfil = "ca-app-pub-8940563656305995/6281938826";
#endif
}

/// <summary>
/// Banner de Google AdMob, la fuente de ingresos definida en el Canvas (publicidad no intrusiva).
/// Solo se muestra en Android; en las demás plataformas queda oculto y no ocupa espacio.
/// Uso en XAML: &lt;ui:AdBanner Placement="Guardados" /&gt;
/// </summary>
public sealed class AdBanner : ContentView
{
#if ANDROID
    private readonly AdBannerHost host = new() { AdUnitId = AdUnits.Explorar };
#endif
    /// <summary>Pantalla donde se muestra: Explorar, Guardados o Perfil (elige el ID de bloque).</summary>
    public string Placement
    {
        get => placement;
        set
        {
            placement = value;
#if ANDROID
            host.AdUnitId = value switch { "Guardados" => AdUnits.Guardados, "Perfil" => AdUnits.Perfil, _ => AdUnits.Explorar };
#endif
        }
    }
    private string placement = "Explorar";

    public AdBanner()
    {
#if ANDROID
        HeightRequest = 50;
        BackgroundColor = Colors.Transparent;
        // Si el anuncio no carga (sin red, bloqueador de anuncios), se oculta la franja para no dejar un espacio vacío.
        host.LoadFinished += (_, loaded) => MainThread.BeginInvokeOnMainThread(() => IsVisible = loaded);
        Content = host;
        SemanticProperties.SetDescription(this, "Publicidad");
#else
        IsVisible = false;
#endif
    }
}

/// <summary>Vista nativa del banner; su handler solo se registra en Android. El ID se lee al crear el anuncio.</summary>
public sealed class AdBannerHost : View
{
    public string AdUnitId { get; set; } = "";
    /// <summary>true si el anuncio cargó; false si falló.</summary>
    public event EventHandler<bool>? LoadFinished;
    public void ReportLoad(bool loaded) => LoadFinished?.Invoke(this, loaded);
}
