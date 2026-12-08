using BogoMaps.Controls;
using Mapsui;
using Mapsui.Layers;
using Mapsui.Nts;
using Mapsui.Projections;
using BogoMaps.Models;
using BogoMaps.Services;
using System.Globalization;
namespace BogoMaps.Pages;

public partial class ReportarPage : BogoMaps.Controls.StitchPage
{
    private string category = "Aceras";
    private List<string> photos = [];
    private MemoryLayer? locationPin;
    private string draftId = Guid.NewGuid().ToString("N");
    private string? draftAccount;
    private bool draftInitialized;
    private MPoint? pendingCenter;
    private double pendingResolution;
    private string lighting = "Sin evaluar";
    private string flow = "Sin evaluar";
    private bool shared;
    private bool anonymous;
    private bool showErrors; // El error de la descripción aparece después del primer intento de publicar.
    private CancellationTokenSource? suggestCancellation;
    // «Reportar un cambio» desde el detalle: el formulario se abre con el lugar del punto original.
    private static PedestrianReport? pendingUpdate;
    private PedestrianReport? updateOf;
    public static void StartUpdate(PedestrianReport original) => pendingUpdate = original;
    public ReportarPage()
    {
        InitializeComponent();
        LocationMap.Map.Layers.Add(Mapsui.Tiling.OpenStreetMap.CreateTileLayer("BogoMaps/1.0 (pedestrian local map)"));
        // El mapa se centra cuando ya tiene tamaño (si se hace antes puede abrir en otra zona).
        LocationMap.SizeChanged += (_, _) => ApplyPendingCenter();
        CenterBogota();
        LocationMap.Map.Tapped += async (_, args) =>
        {
            var point = SphericalMercator.ToLonLat(args.WorldPosition.X, args.WorldPosition.Y);
            if (point.lat is < 3.7 or > 4.9 || point.lon is < -74.6 or > -73.9) return;
            SetLocation(point.lat, point.lon, false);
            args.Handled = true;
            await FillAddressAsync(point.lat, point.lon);
        };
    }
    private void CenterBogota()
    {
        var center = SphericalMercator.FromLonLat(-74.0721, 4.6505);
        CenterMap(new MPoint(center.x, center.y), 18);
    }
    private void CenterMap(MPoint point, double resolution)
    {
        pendingCenter = point; pendingResolution = resolution;
        ApplyPendingCenter();
    }
    private void ApplyPendingCenter()
    {
        if (pendingCenter == null || LocationMap.Width <= 0 || LocationMap.Height <= 0) return;
        LocationMap.Map.Navigator.CenterOnAndZoomTo(pendingCenter, pendingResolution);
        pendingCenter = null;
    }
    // Al tocar el mapa se propone la dirección del punto, sin borrar lo que la persona ya escribió.
    private async Task FillAddressAsync(double latitude, double longitude)
    {
        var draft = draftId;
        var address = await DeviceLocation.DescribeAsync(new Location(latitude, longitude));
        if (draft != draftId || address == null) return;
        if (string.IsNullOrWhiteSpace(AddressEntry.Text)) AddressEntry.Text = address.Length <= 300 ? address : address[..300];
        UbicacionLabel.Text = address;
    }
    private async void OnAddressSearchClicked(object? sender, EventArgs e)
    {
        HideSuggestions();
        var query = AddressEntry.Text?.Trim() ?? "";
        if (!AddressSearchButton.IsEnabled) return;
        if (query.Length < 3)
        {
            await DisplayAlert("Buscar lugar", "Escribe una dirección o el nombre de un lugar de Bogotá.", "OK");
            return;
        }
        AddressEntry.Unfocus();
        var draft = draftId;
        var previous = UbicacionLabel.Text;
        AddressSearchButton.IsEnabled = false;
        UbicacionLabel.Text = "Buscando el lugar…";
        try
        {
            var place = await DeviceLocation.SearchAsync(query);
            if (draft != draftId) return;
            if (place == null)
            {
                UbicacionLabel.Text = previous;
                await DisplayAlert("Buscar lugar", "No encontramos ese lugar en Bogotá. Revisa la dirección (ej.: «Calle 72 # 10-34») o toca el mapa para ubicarlo.", "OK");
                return;
            }
            SetLocation(place.Latitude, place.Longitude, true);
            UbicacionLabel.Text = query;
        }
        finally { AddressSearchButton.IsEnabled = true; }
    }

    // ---- Sugerencias de lugares mientras se escribe (mismo servicio que Explorar) ----
    private async void OnAddressChanged(object? sender, TextChangedEventArgs e)
    {
        suggestCancellation?.Cancel();
        var query = e.NewTextValue?.Trim() ?? "";
        if (query.Length < 3 || !AddressEntry.IsFocused) { HideSuggestions(); return; }
        var cancellation = suggestCancellation = new CancellationTokenSource();
        try { await Task.Delay(400, cancellation.Token); } catch (TaskCanceledException) { return; }
        var places = await PlaceSearch.SuggestAsync(query, cancellation.Token);
        if (cancellation.IsCancellationRequested) return;
        AddressSuggestions.Children.Clear();
        foreach (var place in places)
        {
            var row = new Grid { ColumnDefinitions = { new(new GridLength(24)), new(GridLength.Star) }, ColumnSpacing = 6, Padding = new Thickness(8, 6), MinimumHeightRequest = 44 };
            row.Add(new Label { Text = "📍", FontSize = 14, VerticalOptions = LayoutOptions.Center });
            row.Add(new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center, Children = {
                new Label { Text = place.Title, FontFamily = "JakartaSemiBold", FontSize = 13, TextColor = Res("OnSurface"), MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation },
                new Label { Text = place.Subtitle, FontSize = 11, TextColor = Res("OnSurfaceVariant"), MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation } } }, 1);
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) =>
            {
                HideSuggestions();
                AddressEntry.Unfocus();
                var text = string.IsNullOrEmpty(place.Subtitle) ? place.Title : $"{place.Title}, {place.Subtitle}";
                AddressEntry.Text = text.Length <= 300 ? text : text[..300];
                HideSuggestions(); // Cambiar el texto vuelve a disparar la búsqueda: se cancela.
                SetLocation(place.Latitude, place.Longitude, true);
                UbicacionLabel.Text = place.Title;
            };
            row.GestureRecognizers.Add(tap);
            AddressSuggestions.Children.Add(row);
        }
        if (places.Count == 0)
            AddressSuggestions.Children.Add(new Label { Text = "Sin sugerencias. Pulsa la lupa para buscar de todas formas o toca el mapa.",
                FontSize = 12, TextColor = Res("OnSurfaceVariant"), Margin = new Thickness(8, 6) });
        AddressSuggestionsCard.IsVisible = true;
    }
    private void HideSuggestions()
    {
        suggestCancellation?.Cancel();
        AddressSuggestionsCard.IsVisible = false;
        AddressSuggestions.Children.Clear();
    }

    // ---- Condiciones nocturnas: botones de un toque; tocar de nuevo la opción elegida la quita ----
    private void OnLightingClicked(object? sender, EventArgs e) => lighting = Choose(LightingChoices, sender as Button, lighting);
    private void OnFlowClicked(object? sender, EventArgs e) => flow = Choose(FlowChoices, sender as Button, flow);
    private static string Choose(Grid group, Button? pressed, string current)
    {
        var value = pressed == null || pressed.Text == current ? "Sin evaluar" : pressed.Text;
        foreach (var button in group.Children.OfType<Button>())
        {
            var selected = button.Text == value;
            var tone = CivicVisuals.Assessment(button.Text);
            button.BackgroundColor = selected ? CivicVisuals.Surface(tone) : Res("SurfaceLow");
            button.TextColor = selected ? CivicVisuals.Ink(tone) : Res("OnSurface");
            button.BorderColor = selected ? CivicVisuals.Ink(tone) : Colors.Transparent;
            button.BorderWidth = selected ? 1.5 : 0;
        }
        return value;
    }
    private void OnDescriptionChanged(object? sender, TextChangedEventArgs e)
    {
        DescriptionCounter.Text = $"{e.NewTextValue?.Length ?? 0}/250";
        ShowDescriptionError();
    }
    private bool ShowDescriptionError()
    {
        var missing = string.IsNullOrWhiteSpace(DescriptionEditor.Text);
        DescriptionError.IsVisible = showErrors && missing;
        DescriptionField.StrokeThickness = DescriptionError.IsVisible ? 1.5 : 0;
        return !missing;
    }

    // ---- Compartir y Anónimo: botones conmutables ----
    private void OnShareClicked(object? sender, EventArgs e)
    {
        if (AuthenticationService.Instance.Current == null) return; // El invitado solo guarda en su celular.
        shared = !shared;
        if (!shared) anonymous = false;
        UpdateShareState();
    }
    private void OnAnonClicked(object? sender, EventArgs e)
    {
        if (!shared) return;
        anonymous = !anonymous;
        UpdateShareState();
    }
    private void UpdateShareState()
    {
        var signedIn = AuthenticationService.Instance.Current != null;
        if (!signedIn) shared = anonymous = false;
        StyleToggle(ShareButton, shared, signedIn);
        StyleToggle(AnonButton, anonymous, shared);
        CommunityHint.Text = !signedIn ? "Inicia sesión para publicar. Puedes guardar el reporte en tu celular."
            : !shared ? "Toca «Compartir» para que otras personas vean el reporte."
            : anonymous ? "Se publicará sin tu nombre. Las fotos también se publicarán."
            : "Otras personas verán el reporte y sus fotos.";
        PublicarBtn.Text = shared ? "Publicar en la comunidad" : "Guardar en mi celular";
    }
    private static void StyleToggle(Button button, bool active, bool enabled)
    {
        button.IsEnabled = enabled;
        button.BackgroundColor = Res(active ? "BrandPrimary" : "SurfaceLow");
        button.TextColor = active ? Colors.White : Res(enabled ? "OnSurface" : "Outline");
        button.BorderColor = active ? Res("BrandPrimary") : Res("OutlineVariant");
        button.BorderWidth = active ? 0 : 1;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        var account = AuthenticationService.Instance.Current?.UserId;
        if (draftInitialized && account != draftAccount) ClearDraft();
        draftInitialized = true;
        draftAccount = account;
        if (pendingUpdate is { } original) { pendingUpdate = null; ApplyUpdate(original); }
        UpdateShareState();
    }
    private void ApplyUpdate(PedestrianReport original)
    {
        ClearDraft();
        updateOf = original;
        AddressEntry.Text = original.Address.Length <= 300 ? original.Address : original.Address[..300];
        SetLocation(original.Latitude, original.Longitude, true);
        UbicacionLabel.Text = original.Address;
        HideSuggestions();
        var categories = new[] { "Aceras", "Iluminación", "Accesibilidad", "Cruces", "Obras", "Punto seguro" };
        var index = Array.IndexOf(categories, original.Category);
        if (index >= 0) OnCategoriaTapped(CategoriaGrid.Children.OfType<Border>().ElementAt(index), null!);
        OnGravedadClicked(original.Severity switch { "Bajo" => BtnBajo, "Crítico" => BtnCritico, _ => BtnModerado }, EventArgs.Empty);
        // Un punto de la comunidad se actualiza en la comunidad (si hay sesión); uno local, en el celular.
        shared = original.IsShared && AuthenticationService.Instance.Current != null;
        ShowUpdateBanner();
        _ = FormScroll.ScrollToAsync(0, 0, false);
    }
    private void ShowUpdateBanner()
    {
        UpdateBanner.IsVisible = updateOf != null;
        UpdateLabel.Text = updateOf == null ? "" : $"{updateOf.Description} · {updateOf.CreatedAt.ToLocalTime():dd MMM}";
        FormTitle.Text = updateOf == null ? "Nuevo reporte" : "Reportar un cambio";
        FormIntro.Text = updateOf == null ? "Marca el lugar y cuéntanos qué pasa." : "Cuenta cómo está ahora este lugar. El reporte anterior se conserva.";
    }
    private void OnCancelUpdateClicked(object? sender, EventArgs e)
    {
        updateOf = null;
        ShowUpdateBanner();
    }
    // Si quien actualiza es el autor del reporte anterior, puede marcarlo como solucionado en el mismo paso.
    private async Task OfferResolveAsync(PedestrianReport original)
    {
        var mine = !original.IsShared || original.OwnerId == AuthenticationService.Instance.Current?.UserId;
        if (!mine || original.Resolved) return;
        if (!await DisplayAlert("Reporte anterior", "¿El problema del reporte anterior ya se solucionó?", "Marcar como solucionado", "Mantener activo")) return;
        try { await ReportData.Instance.ChangeAsync(original, "resolve"); }
        catch (Exception ex) { await DisplayAlert("Reporte anterior", ex is CommunityException or FirebaseAuthException or InvalidOperationException ? ex.Message : "No fue posible marcarlo como solucionado. Puedes hacerlo desde su detalle.", "OK"); }
    }
    // Miniaturas de las fotos elegidas: tocar abre el visor; la ✕ quita la foto.
    private void RenderPhotos()
    {
        PhotoStrip.Children.Clear();
        for (var i = 0; i < photos.Count; i++)
        {
            var path = photos[i];
            var position = i;
            var thumb = new Image { Source = path, Aspect = Aspect.AspectFill, WidthRequest = 72, HeightRequest = 72 };
            SemanticProperties.SetDescription(thumb, $"Foto {i + 1}. Toca para verla completa");
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await PhotoViewerPage.ShowAsync(Navigation, photos, position, "Foto adjunta");
            thumb.GestureRecognizers.Add(tap);
            var remove = new Button { Text = "✕", FontSize = 12, WidthRequest = 26, HeightRequest = 26, MinimumWidthRequest = 26, MinimumHeightRequest = 26,
                CornerRadius = 13, Padding = 0, BackgroundColor = Color.FromArgb("#CC000000"), TextColor = Colors.White,
                HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 3, 3, 0) };
            SemanticProperties.SetDescription(remove, $"Quitar foto {i + 1}");
            remove.Clicked += (_, _) =>
            {
                photos.Remove(path);
                try { File.Delete(path); } catch (IOException) { } // Si Windows la tiene bloqueada, se quita igual del reporte.
                RenderPhotos();
            };
            PhotoStrip.Children.Add(new Border { StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
                Content = new Grid { WidthRequest = 72, HeightRequest = 72, Children = { thumb, remove } } });
        }
        PhotoStrip.IsVisible = photos.Count > 0;
        PhotoButton.IsVisible = photos.Count < ReportPhotos.Max;
        PhotoButton.Text = photos.Count == 0 ? "Agregar foto (opcional)" : $"Agregar otra foto ({photos.Count}/{ReportPhotos.Max})";
    }
    private void OnManualLocationClicked(object? sender, EventArgs e) => ManualCoordinates.IsVisible = !ManualCoordinates.IsVisible;
    private void SetLocation(double latitude, double longitude, bool center)
    {
        LatitudeEntry.Text = latitude.ToString(CultureInfo.InvariantCulture);
        LongitudeEntry.Text = longitude.ToString(CultureInfo.InvariantCulture);
        UbicacionLabel.Text = $"Bogotá · {latitude:F5}, {longitude:F5}";
        var point = SphericalMercator.FromLonLat(longitude, latitude);
        if (locationPin != null) LocationMap.Map.Layers.Remove(locationPin);
        locationPin = new MemoryLayer { Features = new[] { new GeometryFeature { Geometry = new NetTopologySuite.Geometries.Point(point.x, point.y), Styles = { new Mapsui.Styles.SymbolStyle { Fill = new Mapsui.Styles.Brush(Mapsui.Styles.Color.Blue), SymbolScale = .8 } } } } };
        LocationMap.Map.Layers.Add(locationPin);
        if (center) CenterMap(new MPoint(point.x, point.y), 3);
        LocationMap.Map.Refresh();
    }
    private static Color Res(string key) => (Color)Application.Current!.Resources[key];

    private void OnCategoriaTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Border tapped)
            return;

        category = new[] { "Aceras", "Iluminación", "Accesibilidad", "Cruces", "Obras", "Punto seguro" }[CategoriaGrid.Children.IndexOf(tapped)];
        foreach (var child in CategoriaGrid.Children.OfType<Border>())
        {
            var selected = child == tapped;
            child.BackgroundColor = Res(selected ? "BrandPrimary" : "SurfaceLow");
            if (child.Content is Grid content)
            {
                foreach (var label in content.Children.OfType<Label>()) label.TextColor = selected ? Colors.White : Res("OnSurface");
                var index = CategoriaGrid.Children.IndexOf(child);
                var appearance = CivicVisuals.Category(new[] { "Aceras", "Iluminación", "Accesibilidad", "Cruces", "Obras", "Punto seguro" }[index]);
                foreach (var image in content.Children.OfType<Image>()) image.Source = selected ? $"{appearance.Icon}_white.png" : CivicVisuals.IconSource(appearance.Icon, appearance.Tone);
            }
        }
        if (category == "Punto seguro") OnGravedadClicked(BtnBajo, EventArgs.Empty);
        // Si el problema principal es la luz, la pregunta de iluminación se marca sola (se puede cambiar).
        if (category == "Iluminación" && lighting == "Sin evaluar")
            lighting = Choose(LightingChoices, LightingChoices.Children.OfType<Button>().First(b => b.Text == "Deficiente"), lighting);
    }

    private void OnGravedadClicked(object? sender, EventArgs e)
    {
        if (sender is not Button pressed)
            return;

        foreach (var btn in new[] { BtnBajo, BtnModerado, BtnCritico })
        {
            btn.BackgroundColor = Colors.Transparent;
            btn.TextColor = Res("OnSurfaceVariant");
        }

        if (pressed == BtnBajo)
        {
            pressed.BackgroundColor = Res("SecondaryContainer");
            pressed.TextColor = Res("OnSecondaryContainer");
            GravedadLabel.Text = "Bajo";
            GravedadLabel.TextColor = Res("BrandSecondary");
        }
        else if (pressed == BtnModerado)
        {
            pressed.BackgroundColor = Res("TertiaryFixed");
            pressed.TextColor = Res("OnTertiaryFixed");
            GravedadLabel.Text = "Moderado";
            GravedadLabel.TextColor = Res("TertiaryContainer");
        }
        else
        {
            pressed.BackgroundColor = Res("ErrorContainer");
            pressed.TextColor = Res("OnErrorContainer");
            GravedadLabel.Text = "Crítico";
            GravedadLabel.TextColor = Res("BrandError");
        }
    }

    private async void OnGpsClicked(object? sender, EventArgs e)
    {
        if (!GpsButton.IsEnabled) return;
        HideSuggestions();
        var draft = draftId;
        GpsButton.IsEnabled = false;
        UbicacionLabel.Text = "Obteniendo tu ubicación…";
        try
        {
            var location = await DeviceLocation.GetAsync();
            if (draft != draftId) return;
            SetLocation(location.Latitude, location.Longitude, true);
            var address = await DeviceLocation.DescribeAsync(location);
            if (draft != draftId) return;
            if (address != null && string.IsNullOrWhiteSpace(AddressEntry.Text)) AddressEntry.Text = address.Length <= 300 ? address : address[..300];
            if (address != null) UbicacionLabel.Text = address;
        }
        catch (Exception ex) { await DisplayAlert("GPS", ex.Message, "OK"); }
        finally { GpsButton.IsEnabled = true; }
    }
    private async void OnFotoClicked(object? sender, EventArgs e)
    {
        if (!PhotoButton.IsEnabled) return;
        var draft = draftId;
        PhotoButton.IsEnabled = false;
        try
        {
            var option = await DisplayActionSheet("Evidencia visual", "Cancelar", null, "Tomar foto", "Elegir de la galería");
            FileResult? file;
            if (option == "Tomar foto")
            {
                if (!MediaPicker.Default.IsCaptureSupported) { await DisplayAlert("Cámara", "No hay una cámara disponible. Puedes elegir una foto de la galería.", "OK"); return; }
                file = await MediaPicker.Default.CapturePhotoAsync();
            }
            else if (option == "Elegir de la galería") file = await MediaPicker.Default.PickPhotoAsync();
            else return;
            if (file == null || draft != draftId) return;
            if (photos.Count >= ReportPhotos.Max) return;
            // Se copia primero y luego se guarda una versión reducida, enderezada y sin metadatos (sin ubicación GPS).
            var temporary = Path.Combine(FileSystem.CacheDirectory, Guid.NewGuid() + Path.GetExtension(file.FileName));
            var destination = Path.Combine(FileSystem.AppDataDirectory, Guid.NewGuid().ToString("N") + ".jpg");
            try
            {
                using (var input = await file.OpenReadAsync())
                using (var output = File.Create(temporary)) await input.CopyToAsync(output);
                await ReportPhotos.CompressAsync(temporary, destination);
            }
            finally { try { File.Delete(temporary); } catch (IOException) { } }
            if (draft != draftId || photos.Count >= ReportPhotos.Max) { File.Delete(destination); return; }
            photos.Add(destination);
            RenderPhotos();
        }
        catch (Exception) { await DisplayAlert("Foto", "No fue posible obtener la foto. Revisa los permisos o elige otra desde la galería.", "OK"); }
        finally { PhotoButton.IsEnabled = true; }
    }
    private async void OnPublicarClicked(object? sender, EventArgs e)
    {
        if (!PublicarBtn.IsEnabled) return;
        PublicarBtn.IsEnabled = false;
        try
        {
            if (!double.TryParse(LatitudeEntry.Text?.Replace(',', '.'), CultureInfo.InvariantCulture, out var latitude) ||
                !double.TryParse(LongitudeEntry.Text?.Replace(',', '.'), CultureInfo.InvariantCulture, out var longitude))
                throw new ArgumentException("Elige el lugar: búscalo, usa tu GPS o toca el mapa.");
            showErrors = true;
            if (!ShowDescriptionError()) { DescriptionEditor.Focus(); return; }
            var report = new PedestrianReport { Id = draftId, Category = category, Description = DescriptionEditor.Text?.Trim() ?? "",
                Address = AddressEntry.Text?.Trim() ?? "", Latitude = latitude, Longitude = longitude,
                Severity = GravedadLabel.Text, Photos = photos.ToList(), Photo = photos.FirstOrDefault(), Anonymous = anonymous,
                // Solo se preguntan iluminación y flujo de personas; los demás campos se envían "Sin evaluar" (compatibles con las reglas).
                Lighting = lighting, Flow = flow };
            if (string.IsNullOrWhiteSpace(report.Address)) throw new ArgumentException("Escribe una dirección o referencia del lugar.");
            var publish = shared;
            var photoWarning = "";
            if (publish)
            {
                // Las fotos se suben antes de publicar: si la publicación falla y se reintenta, la foto ya subida se reutiliza.
                if (report.Photos.Count > 0 && AuthenticationService.Instance.Current != null)
                {
                    PublicarBtn.Text = "Subiendo fotos…";
                    var uploaded = await ReportPhotos.UploadAsync(report.Id, report.Photos);
                    if (uploaded < report.Photos.Count)
                        photoWarning = $"\n\n{report.Photos.Count - uploaded} de {report.Photos.Count} fotos no se pudieron subir; quedaron solo en tu celular.";
                }
                await ReportData.Instance.PublishAsync(report);
            }
            else await LocalRepository.Instance.SaveAsync(report);
            var message = (publish ? ReportData.Instance.Notice : "Guardado en este dispositivo. No se ha enviado a la comunidad.") + photoWarning;
            var original = updateOf;
            ClearDraft();
            await DisplayAlert(publish ? "Reporte publicado" : "Reporte guardado", message, "OK");
            if (original != null) await OfferResolveAsync(original);
            await Shell.Current.GoToAsync("//explorar");
        }
        catch (Exception ex) { await DisplayAlert("No se confirmó el guardado", ex is CommunityException or FirebaseAuthException or ArgumentException or InvalidOperationException ? ex.Message : "No fue posible confirmar el guardado. Conservamos el borrador para que puedas reintentarlo cuando tengas conexión.", "OK"); }
        finally { PublicarBtn.IsEnabled = true; UpdateShareState(); }
    }
    private void ClearDraft()
    {
        draftId = Guid.NewGuid().ToString("N");
        photos = [];
        updateOf = null;
        ShowUpdateBanner();
        DescriptionEditor.Text = AddressEntry.Text = LatitudeEntry.Text = LongitudeEntry.Text = "";
        shared = anonymous = false;
        showErrors = false;
        DescriptionError.IsVisible = false;
        DescriptionField.StrokeThickness = 0;
        UpdateShareState();
        lighting = Choose(LightingChoices, null, lighting);
        flow = Choose(FlowChoices, null, flow);
        HideSuggestions();
        RenderPhotos();
        UbicacionLabel.Text = "Selecciona un punto en Bogotá";
        if (locationPin != null) LocationMap.Map.Layers.Remove(locationPin);
        ManualCoordinates.IsVisible = false;
        CenterBogota();
    }

}
