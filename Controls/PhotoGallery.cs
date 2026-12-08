using BogoMaps.Pages;

namespace BogoMaps.Controls;

/// <summary>
/// Muestra una o varias fotos de un reporte: una a la vez, con flechas y contador ("2/3") cuando hay más de una.
/// Al tocar la foto se abre el visor a pantalla completa en esa misma foto.
/// </summary>
public sealed class PhotoGallery : ContentView
{
    private readonly Image image = new() { Aspect = Aspect.AspectFill };
    private readonly Label counter = new() { TextColor = Colors.White, FontFamily = "InterSemiBold", FontSize = 11 };
    private readonly Border counterBadge;
    private readonly Button previous, next;
    private readonly Border frame;
    private IReadOnlyList<string> photos = [];
    private int index;

    public string? Caption { get; set; }
    public int Count => photos.Count;
    /// <summary>Radio de las esquinas (0 = rectangular).</summary>
    public double CornerRadius
    {
        get => cornerRadius;
        set { cornerRadius = value; frame.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = value }; }
    }
    private double cornerRadius;

    public PhotoGallery()
    {
        IsVisible = false;
        counterBadge = new Border { Content = counter, BackgroundColor = Color.FromArgb("#99000000"), StrokeThickness = 0, Padding = new Thickness(8, 3),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }, HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Start, Margin = new Thickness(10), InputTransparent = true };
        previous = Arrow("‹", LayoutOptions.Start, -1, "Foto anterior");
        next = Arrow("›", LayoutOptions.End, 1, "Foto siguiente");
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => { if (photos.Count > 0) await PhotoViewerPage.ShowAsync(Navigation, photos, index, Caption); };
        image.GestureRecognizers.Add(tap);
        foreach (var direction in new[] { SwipeDirection.Left, SwipeDirection.Right })
        {
            var swipe = new SwipeGestureRecognizer { Direction = direction };
            swipe.Swiped += (_, _) => Move(direction == SwipeDirection.Left ? 1 : -1);
            image.GestureRecognizers.Add(swipe);
        }
        SemanticProperties.SetDescription(image, "Foto del reporte. Toca para verla completa");
        frame = new Border { StrokeThickness = 0, Padding = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 0 },
            Content = new Grid { IsClippedToBounds = true, Children = { image, counterBadge, previous, next } } };
        Content = frame;
    }

    private Button Arrow(string text, LayoutOptions side, int step, string description)
    {
        var button = new Button { Text = text, FontSize = 22, WidthRequest = 36, HeightRequest = 36, CornerRadius = 18, Padding = 0,
            BackgroundColor = Color.FromArgb("#80000000"), TextColor = Colors.White, HorizontalOptions = side,
            VerticalOptions = LayoutOptions.Center, Margin = new Thickness(8, 0) };
        SemanticProperties.SetDescription(button, description);
        button.Clicked += (_, _) => Move(step);
        return button;
    }

    public void SetPhotos(IReadOnlyList<string> list)
    {
        photos = list;
        index = 0;
        IsVisible = photos.Count > 0;
        Show();
    }

    private void Move(int step)
    {
        if (photos.Count < 2) return;
        index = (index + step + photos.Count) % photos.Count;
        Show();
    }

    private void Show()
    {
        image.Source = photos.Count == 0 ? null : Source(photos[index]);
        var several = photos.Count > 1;
        counter.Text = several ? $"{index + 1}/{photos.Count}" : "";
        counterBadge.IsVisible = previous.IsVisible = next.IsVisible = several;
    }

    /// <summary>Fuente de imagen para una ruta local o una dirección https (con caché de una semana).</summary>
    public static ImageSource Source(string photo) => photo.StartsWith("https://", StringComparison.Ordinal)
        ? new UriImageSource { Uri = new Uri(photo), CacheValidity = TimeSpan.FromDays(7) }
        : ImageSource.FromFile(photo);
}
