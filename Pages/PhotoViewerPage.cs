namespace BogoMaps.Pages;

/// <summary>
/// Visor de fotos a pantalla completa: muestra la imagen completa (sin recortar),
/// permite ampliar con dos dedos o doble toque, desplazarla cuando está ampliada y pasar entre varias fotos.
/// </summary>
public sealed class PhotoViewerPage : ContentPage
{
    private const double MaxScale = 5;
    private readonly Image image;
    private readonly Label counter;
    private readonly IReadOnlyList<string> photos;
    private int index;
    private double startScale = 1, panX, panY;

    public PhotoViewerPage(IReadOnlyList<string> photos, int index, string? caption = null)
    {
        this.photos = photos;
        this.index = Math.Clamp(index, 0, photos.Count - 1);
        BackgroundColor = Colors.Black;
        Shell.SetNavBarIsVisible(this, false);
        image = new Image { Aspect = Aspect.AspectFit, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill };
        SemanticProperties.SetDescription(image, caption ?? "Foto del reporte");

        var pinch = new PinchGestureRecognizer();
        pinch.PinchUpdated += OnPinch;
        var pan = new PanGestureRecognizer();
        pan.PanUpdated += OnPan;
        var doubleTap = new TapGestureRecognizer { NumberOfTapsRequired = 2 };
        doubleTap.Tapped += (_, _) => _ = SetScaleAsync(image.Scale > 1.05 ? 1 : 2.5);
        var surface = new Grid { IsClippedToBounds = true, Children = { image } };
        surface.GestureRecognizers.Add(pinch);
        surface.GestureRecognizers.Add(pan);
        surface.GestureRecognizers.Add(doubleTap);

        var close = new Button { Text = "✕", FontSize = 20, WidthRequest = 48, HeightRequest = 48, CornerRadius = 24, Padding = 0,
            BackgroundColor = Color.FromArgb("#99000000"), TextColor = Colors.White, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(16) };
        SemanticProperties.SetDescription(close, "Cerrar foto");
        close.Clicked += async (_, _) => await Navigation.PopModalAsync();

        var hint = new Label { Text = caption is null ? "Pellizca o toca dos veces para ampliar" : $"{caption}\nPellizca o toca dos veces para ampliar",
            TextColor = Color.FromArgb("#CCFFFFFF"), FontSize = 12, HorizontalTextAlignment = TextAlignment.Center,
            VerticalOptions = LayoutOptions.End, Margin = new Thickness(16, 0, 16, 28), InputTransparent = true };

        counter = new Label { TextColor = Colors.White, FontFamily = "InterSemiBold", FontSize = 13, HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 28, 0, 0), InputTransparent = true };
        var layout = new Grid { Children = { surface, hint, close, counter } };
        if (photos.Count > 1)
        {
            layout.Add(Arrow("‹", LayoutOptions.Start, -1, "Foto anterior"));
            layout.Add(Arrow("›", LayoutOptions.End, 1, "Foto siguiente"));
        }
        Content = layout;
        ShowCurrent();
    }

    private Button Arrow(string text, LayoutOptions side, int step, string description)
    {
        var button = new Button { Text = text, FontSize = 28, WidthRequest = 48, HeightRequest = 48, CornerRadius = 24, Padding = 0,
            BackgroundColor = Color.FromArgb("#99000000"), TextColor = Colors.White, HorizontalOptions = side, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(12, 0) };
        SemanticProperties.SetDescription(button, description);
        button.Clicked += (_, _) => { index = (index + step + photos.Count) % photos.Count; ShowCurrent(); };
        return button;
    }

    private void ShowCurrent()
    {
        image.Scale = 1;
        image.TranslationX = image.TranslationY = 0;
        image.Source = Controls.PhotoGallery.Source(photos[index]);
        counter.Text = photos.Count > 1 ? $"{index + 1} de {photos.Count}" : "";
    }

    protected override bool OnBackButtonPressed()
    {
        _ = Navigation.PopModalAsync();
        return true;
    }

    private void OnPinch(object? sender, PinchGestureUpdatedEventArgs e)
    {
        if (e.Status == GestureStatus.Started) startScale = image.Scale;
        else if (e.Status == GestureStatus.Running) image.Scale = Math.Clamp(startScale * e.Scale, 1, MaxScale);
        else if (e.Status is GestureStatus.Completed or GestureStatus.Canceled) Clamp();
    }

    private void OnPan(object? sender, PanUpdatedEventArgs e)
    {
        if (image.Scale <= 1.01) return;
        if (e.StatusType == GestureStatus.Started) { panX = image.TranslationX; panY = image.TranslationY; }
        else if (e.StatusType == GestureStatus.Running) { image.TranslationX = panX + e.TotalX; image.TranslationY = panY + e.TotalY; Clamp(); }
    }

    private async Task SetScaleAsync(double scale)
    {
        await Task.WhenAll(image.ScaleTo(scale, 180, Easing.CubicOut), image.TranslateTo(0, 0, 180, Easing.CubicOut));
    }

    // Evita que la foto se salga por completo de la pantalla al moverla.
    private void Clamp()
    {
        if (image.Scale <= 1.01) { image.TranslationX = image.TranslationY = 0; return; }
        var maxX = Width * (image.Scale - 1) / 2;
        var maxY = Height * (image.Scale - 1) / 2;
        image.TranslationX = Math.Clamp(image.TranslationX, -maxX, maxX);
        image.TranslationY = Math.Clamp(image.TranslationY, -maxY, maxY);
    }

    /// <summary>Abre el visor si la foto existe en el dispositivo o es una dirección https.</summary>
    public static Task ShowAsync(INavigation navigation, string? path, string? caption = null) =>
        ShowAsync(navigation, string.IsNullOrEmpty(path) ? [] : [path], 0, caption);

    /// <summary>Abre el visor con varias fotos, empezando por <paramref name="index"/>.</summary>
    public static async Task ShowAsync(INavigation navigation, IReadOnlyList<string> photos, int index, string? caption = null)
    {
        var available = photos.Where(p => p.StartsWith("https://", StringComparison.Ordinal) || File.Exists(p)).ToList();
        if (available.Count == 0) return;
        await navigation.PushModalAsync(new PhotoViewerPage(available, Math.Min(index, available.Count - 1), caption));
    }
}
