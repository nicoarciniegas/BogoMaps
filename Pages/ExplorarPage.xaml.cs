using Mapsui.UI.Maui.Extensions;
using BogoMaps.Controls;
using BogoMaps.Models;
using BogoMaps.Services;
using Mapsui;
using Mapsui.Layers;
using Mapsui.Projections;
using Mapsui.Styles;
using Mapsui.Nts;

namespace BogoMaps.Pages;

public partial class ExplorarPage : BogoMaps.Controls.StitchPage, IQueryAttributable
{
    private List<PedestrianReport> reports = [];
    private string category = "Todos";
    private MemoryLayer? points;
    private MemoryLayer? userLocation;
    private MemoryLayer? searchPin;
    private int searchVersion;
    private MPoint? pendingCenter;
    private double pendingResolution;
    private string? selectedId;
    private bool focusRequested;
    private PedestrianReport? selected;
    private ReportCursor? next;
    private bool refreshing;
    private bool scopeInitialized;
    private string? visibleScope;
    private int selectionVersion;
    private bool updatingSelection;
    private CancellationTokenSource? suggestCancellation;
    private bool initialLocationTried;
    private int visibleCount;
    private Location? userPosition; // Última ubicación conocida del usuario (permiso ya dado o "Cerca de mí").
    private double rangeKm; // 0 = toda la ciudad.
    private async Task RefreshCommunityAsync(bool more)
    {
        if (refreshing) return;
        refreshing = true;
        _ = SpinRefreshAsync();
        var startScope = AuthenticationService.Instance.Current?.UserId;
        RefreshCommunityButton.IsEnabled = MoreCommunityButton.IsEnabled = false;
        try
        {
            var page = await ReportData.Instance.FeedAsync(more ? next : null);
            reports = more ? reports.Concat(page.Reports).DistinctBy(r => r.Id).ToList() : page.Reports;
            next = page.Next;
            MoreCommunityButton.IsVisible = next != null;
            // Solo se avisa cuando algo requiere atención (sin conexión, copia local); el "actualizado" ya lo indica el botón ↻.
            SetNotice(ReportData.Instance.NoticeIsWarning ? ReportData.Instance.Notice : null);
        }
        finally
        {
            refreshing = false; RefreshCommunityButton.IsEnabled = MoreCommunityButton.IsEnabled = true;
            if (AuthenticationService.Instance.Current?.UserId != startScope) { reports = []; selectedId = null; next = null; MoreCommunityButton.IsVisible = false; Render(); }
        }
    }
    // El botón ↻ gira mientras se actualizan los reportes.
    private async Task SpinRefreshAsync()
    {
        while (refreshing) await RefreshIcon.RelRotateTo(360, 700, Easing.Linear);
        RefreshIcon.Rotation = 0;
    }
    private async void OnRefreshCommunityClicked(object? sender, EventArgs e) => await RefreshFromButtonAsync(false);
    private async void OnMoreCommunityClicked(object? sender, EventArgs e) => await RefreshFromButtonAsync(true);
    private async Task RefreshFromButtonAsync(bool more)
    {
        try { await RefreshCommunityAsync(more); Render(); }
        catch (Exception ex) { await DisplayAlert("Comunidad", ex is CommunityException or FirebaseAuthException ? ex.Message : "No fue posible actualizar. Tus datos locales se conservan.", "OK"); }
    }
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("reportId", out var value)) { selectedId = value.ToString(); focusRequested = true; }
    }
    public ExplorarPage()
    {
        InitializeComponent();
        CityMap.SizeChanged += (_, _) => ApplyPendingCenter();
        ReportSheet.CoverageChanged += (_, _) => UpdateMapOverlays();
        ReportSheet.PositionChanged += async (_, _) =>
        {
            UpdateSheetDetails();
            if (ReportSheet.Position == MapSheetPosition.Expanded) await ReloadSelectedAsync();
        };
        CityMap.Map.Layers.Add(Mapsui.Tiling.OpenStreetMap.CreateTileLayer("BogoMaps/1.0 (pedestrian local map)"));
        CityMap.Map.Tapped += async (_, args) =>
        {
            HideSuggestions();
            if (points == null) return;
            var feature = args.GetMapInfo(new[] { points }).Feature;
            if (feature?["ReportId"] is string id)
            {
                args.Handled = true;
                selectedId = id;
                ShowSelected(reports.FirstOrDefault(r => r.Id == id));
                SearchEntry.Unfocus();
                await ReportSheet.MoveToAsync(MapSheetPosition.Half);
            }
            else await ReportSheet.MoveToAsync(MapSheetPosition.Peek);
        };
        var center = SphericalMercator.FromLonLat(-74.0721, 4.6505);
        CenterMap(new MPoint(center.x, center.y), 20);
    }



    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var scope = AuthenticationService.Instance.Current?.UserId;
        if (!scopeInitialized || visibleScope != scope)
        {
            scopeInitialized = true; visibleScope = scope;
            reports = []; selectedId = null; focusRequested = false; category = "Todos";
            if (userLocation != null) { CityMap.Map.Layers.Remove(userLocation); userLocation = null; }
            userPosition = null; rangeKm = 0;
            UpdateChips(FilterChips.Children.OfType<Border>().First());
            SearchEntry.Text = "";
            var center = SphericalMercator.FromLonLat(-74.0721, 4.6505);
            CenterMap(new MPoint(center.x, center.y), 20);
            Render();
            await ReportSheet.MoveToAsync(MapSheetPosition.Peek, false);
            if (!initialLocationTried) { initialLocationTried = true; _ = CenterOnUserIfAllowedAsync(); }
        }
        SetNotice(null);
        // El invitado también puede consultar la comunidad (solo lectura), así que el botón se muestra a todos.
        RefreshCommunityButton.IsVisible = true;
        try
        {
            await RefreshCommunityAsync(false);
            if (focusRequested && selectedId != null && !reports.Any(r => r.Id == selectedId))
            {
                var target = await ReportData.Instance.GetAsync(selectedId);
                if (target != null) reports.Add(target);
            }
            if (focusRequested)
            {
                category = "Todos";
                UpdateChips(FilterChips.Children.OfType<Border>().First());
                SearchEntry.Text = "";
            }
            Render();
            if (ReportSheet.Position == MapSheetPosition.Expanded) await ReloadSelectedAsync();
        }
        catch (Exception ex) { await DisplayAlert("Reportes", ex is CommunityException or FirebaseAuthException ? ex.Message : "No se pudieron actualizar los reportes. Los datos locales se conservan.", "OK"); }
    }
    protected override void OnDisappearing()
    {
        selectionVersion++;
        ReportSheet.CancelMotion();
        base.OnDisappearing();
    }
    private void Render()
    {
        var filtered = Filtered();
        // Con ubicación conocida, la lista va de la más cercana a la más lejana y muestra la distancia.
        ReportCards.Fill(ReportList, filtered, OnReportChosenAsync, userPosition == null ? null : DistanceKm);
        UpdateRangeChoices();
        visibleCount = filtered.Count;
        // Solo se muestra un reporte si la persona lo eligió (marcador, tarjeta, búsqueda o "Ver en mapa"); ya no se abre el más reciente por defecto.
        ShowSelected(filtered.FirstOrDefault(r => r.Id == selectedId));
        if (focusRequested && selected != null)
        {
            var center = SphericalMercator.FromLonLat(selected.Longitude, selected.Latitude);
            CenterMap(new MPoint(center.x, center.y), 5);
            focusRequested = false;
        }
        if (points != null) CityMap.Map.Layers.Remove(points);
        points = new MemoryLayer { Name = "Reportes", Features = filtered.Select(r =>
        {
            var position = SphericalMercator.FromLonLat(r.Longitude, r.Latitude);
            var feature = new GeometryFeature { Geometry = new NetTopologySuite.Geometries.Point(position.x, position.y), Styles = { new SymbolStyle { Fill = new Mapsui.Styles.Brush(CivicVisuals.Ink(CivicVisuals.State(r.Resolved, r.Severity)).ToMapsui()), SymbolScale = .6 } } };
            feature["ReportId"] = r.Id;
            return feature;
        }).ToArray() };
        CityMap.Map.Layers.Add(points);
        CityMap.Map.Refresh();
    }
    private void ShowSelected(PedestrianReport? report)
    {
        selectionVersion++;
        selected = report;
        selectedId = report?.Id;
        ReportSheet.Title = report?.Description ?? "Explora Bogotá a pie";
        ReportSheet.Subtitle = report?.Address ?? (visibleCount == 1 ? "1 reporte · desliza para verlo" : $"{visibleCount} reportes · desliza para verlos");
        SelectedFullDescription.Text = report?.Description ?? "";
        SelectedAddress.Text = report?.Address ?? (visibleCount == 0 ? "Todavía no hay reportes en esta selección. Añade un punto para empezar." : "Toca un marcador o un reporte de la lista para ver su información.");
        // La dirección ya aparece en la cabecera del panel; aquí solo se muestra el texto de ayuda cuando no hay selección.
        SelectedAddress.IsVisible = report == null;
        // Sin reporte elegido, la cabecera (icono, estado y fecha) no aporta nada: se oculta.
        SelectedHeader.IsVisible = report != null;
        SelectedStatus.Text = report == null ? "TU RED PEATONAL" : $"{(report.IsDemo ? "PRUEBA · " : "")}{report.Category.ToUpperInvariant()} · {(report.Resolved ? "SOLUCIONADO" : "ACTIVO")}";
        var appearance = report == null ? (Icon: "ui_compass", Tone: CivicTone.Blue) : CivicVisuals.Category(report.Category);
        SelectedIcon.SetAppearance(appearance.Icon, appearance.Tone);
        var stateTone = report == null ? CivicTone.Blue : CivicVisuals.State(report.Resolved, report.Severity);
        SelectedBadge.BackgroundColor = CivicVisuals.Surface(stateTone);
        SelectedStatus.TextColor = CivicVisuals.Ink(stateTone);
        SelectedUpdated.Text = report == null ? "Bogotá D.C." : $"Reportado el {report.CreatedAt.ToLocalTime():dd MMM · HH:mm}";
        SelectedAction.Text = report == null ? "Crear un reporte" : "Más información ↑";
        if (report?.Id != galleryReportId)
        {
            galleryReportId = report?.Id;
            SelectedGallery.Caption = report?.Address;
            SelectedGallery.SetPhotos(ReportPhotos.Local(report));
            if (report != null) _ = LoadSelectedPhotosAsync(report);
        }
        ReportDetailViews.FillAssessments(SheetAssessments, report);
        var saved = report?.Saved == true;
        var confirmed = report?.Confirmed == true;
        ReportDetailViews.StyleAction(SheetSaveButton, saved ? "ui_save_green.png" : "ui_save_blue.png", saved ? "Guardado" : "Guardar", active: saved);
        ReportDetailViews.StyleAction(SheetConfirmButton, confirmed ? "ui_check_green.png" : "ui_check.png", confirmed ? "Confirmado" : "Confirmar", active: confirmed);
        ReportDetailViews.StyleAction(SheetFlagButton, "ui_flag_red.png", "Reportar", danger: true);
        SheetConfirmButton.IsEnabled = report != null && !report.Confirmed;
        SheetResolveButton.Text = report?.Resolved == true ? "Reabrir reporte" : "Marcar como solucionado";
        SheetResolveButton.IsVisible = report != null && (!report.IsShared || report.OwnerId == AuthenticationService.Instance.Current?.UserId);
        var canFlag = report != null && report.IsShared && AuthenticationService.Instance.Current != null && report.OwnerId != AuthenticationService.Instance.Current.UserId;
        SheetFlagButton.IsVisible = canFlag;
        Grid.SetColumnSpan(SheetConfirmButton, canFlag ? 1 : 2);
        SetSheetNotice(report?.IsShared == true && ReportData.Instance.NoticeIsWarning ? ReportData.Instance.Notice : null);
        UpdateSheetDetails();
    }
    private void UpdateSheetDetails()
    {
        ExpandedDetails.IsVisible = selected != null && ReportSheet.Position == MapSheetPosition.Expanded;
        SelectedAction.IsVisible = selected == null || ReportSheet.Position != MapSheetPosition.Expanded;
        SheetActions.IsEnabled = selected != null && !updatingSelection;
    }
    private void UpdateMapOverlays()
    {
        var available = ReportSheet.MapVisibleHeight;
        MapAttribution.Margin = new Thickness(10, 0, 10, ReportSheet.VisibleHeight + 8);
        MapZoomButtons.Margin = new Thickness(12, 0, 12, ReportSheet.VisibleHeight + 34);
        MapAttribution.IsVisible = available > 145;
        MapZoomButtons.IsVisible = available > 330;
        SearchOverlay.IsVisible = available > 135;
        if (!SearchOverlay.IsVisible && SearchEntry.IsFocused) SearchEntry.Unfocus();
    }
    private async void OnSelectedClicked(object? sender, EventArgs e)
    {
        if (selected == null) await Shell.Current.GoToAsync("//reportar");
        else await ReportSheet.MoveToAsync(MapSheetPosition.Expanded);
    }
    private async Task OnReportChosenAsync(PedestrianReport report)
    {
        ShowSelected(report);
        var point = SphericalMercator.FromLonLat(report.Longitude, report.Latitude);
        CenterMap(new MPoint(point.x, point.y), 5);
        // La información del reporte está arriba del panel: se sube hasta ella en lugar de quedarse en la lista.
        await ReportSheet.ScrollToTopAsync();
        if (ReportSheet.Position == MapSheetPosition.Expanded) await ReloadSelectedAsync();
        else await ReportSheet.MoveToAsync(MapSheetPosition.Expanded);
    }
    private async Task ReloadSelectedAsync()
    {
        if (selected == null || updatingSelection) return;
        var version = selectionVersion;
        var id = selected.Id;
        var scope = AuthenticationService.Instance.Current?.UserId;
        SheetActions.IsEnabled = false;
        try
        {
            var current = await ReportData.Instance.GetAsync(id);
            if (version != selectionVersion || scope != AuthenticationService.Instance.Current?.UserId) return;
            if (current == null) { SetSheetNotice("Este reporte ya no está disponible."); return; }
            var index = reports.FindIndex(r => r.Id == id);
            if (index >= 0) reports[index] = current;
            ShowSelected(current);
        }
        catch (Exception ex)
        {
            if (version == selectionVersion) SetSheetNotice(ex is CommunityException or FirebaseAuthException ? ex.Message : "No fue posible actualizar el punto; se muestra la información disponible.");
        }
        finally { if (selected?.Id == id) UpdateSheetDetails(); }
    }
    private async void OnSheetSaveClicked(object? sender, EventArgs e) => await ChangeSelectionAsync("save");
    private string? galleryReportId;
    // Las fotos de reportes de otras personas están en Cloudinary: se buscan sin bloquear el panel.
    private async Task LoadSelectedPhotosAsync(PedestrianReport report)
    {
        if (ReportPhotos.Local(report).Count > 0 || !report.IsShared) return;
        var photos = await ReportPhotos.ForDisplayAsync(report);
        if (galleryReportId == report.Id) SelectedGallery.SetPhotos(photos);
    }
    private async void OnSheetConfirmClicked(object? sender, EventArgs e) => await ChangeSelectionAsync("confirm");
    private async void OnSheetResolveClicked(object? sender, EventArgs e) => await ChangeSelectionAsync("resolve");
    private async void OnSheetFlagClicked(object? sender, EventArgs e)
    {
        var reason = await DisplayActionSheet("¿Por qué reportas este contenido?", "Cancelar", null, FirestoreReportClient.FlagReasons);
        if (reason != null && FirestoreReportClient.FlagReasons.Contains(reason)) await ChangeSelectionAsync("flag:" + reason);
    }
    private async Task ChangeSelectionAsync(string action)
    {
        if (selected == null || updatingSelection) return;
        updatingSelection = true;
        SheetActions.IsEnabled = false;
        var id = selected.Id;
        var scope = AuthenticationService.Instance.Current?.UserId;
        try
        {
            var current = await ReportData.Instance.ChangeAsync(selected, action);
            if (scope != AuthenticationService.Instance.Current?.UserId) return;
            var index = reports.FindIndex(r => r.Id == id);
            if (index >= 0) reports[index] = current;
            if (selected?.Id == id) { selectedId = id; Render(); SetSheetNotice(ReportData.Instance.NoticeIsWarning ? ReportData.Instance.Notice : null); }
            if (action.StartsWith("flag:", StringComparison.Ordinal)) await DisplayAlert("Gracias", ReportData.Instance.Notice, "OK");
        }
        catch (Exception ex) { await DisplayAlert("No se confirmó el cambio", ex is CommunityException or FirebaseAuthException or InvalidOperationException ? ex.Message : "No fue posible guardar el cambio. Revisa la conexión.", "OK"); }
        finally { updatingSelection = false; UpdateSheetDetails(); }
    }
    private async void OnSearchCompleted(object? sender, EventArgs e)
    {
        SearchEntry.Unfocus();
        HideSuggestions();
        var query = SearchEntry.Text?.Trim() ?? "";
        if (query.Length == 0) return;
        var version = ++searchVersion;
        // 1) Si la búsqueda coincide con reportes, se centra el mapa en ellos.
        var matches = Filtered();
        if (matches.Count > 0)
        {
            CenterOn(matches);
            ShowSelected(matches.OrderByDescending(r => r.CreatedAt).First());
            await ReportSheet.MoveToAsync(MapSheetPosition.Half);
            return;
        }
        // 2) Si no, se busca la dirección con el geocodificador del dispositivo y se lleva el mapa allí.
        SetNotice("Buscando la dirección…");
        var place = await DeviceLocation.SearchAsync(query);
        if (version != searchVersion) return;
        if (place == null)
        {
            SetNotice(null);
            await DisplayAlert("Buscar", "No encontramos esa dirección en Bogotá. Prueba con el formato «Calle 72 # 10-34» o el nombre de un barrio o lugar.", "OK");
            return;
        }
        await ChoosePlaceAsync(place.Latitude, place.Longitude, query);
    }
    private List<PedestrianReport> Filtered()
    {
        // Tolerante a tildes, mayúsculas y pequeños errores de escritura.
        var query = SearchEntry.Text?.Trim() ?? "";
        return reports.Where(r => (category == "Todos" || r.Category == category) && TextMatch.Matches(query, $"{r.Address} {r.Description} {r.Category}")
            && (rangeKm <= 0 || userPosition == null || DistanceKm(r) <= rangeKm)).ToList();
    }
    private double DistanceKm(PedestrianReport r) => userPosition == null ? 0 : Location.CalculateDistance(userPosition, r.Latitude, r.Longitude, DistanceUnits.Kilometers);

    // ---- Alcance por distancia ----
    private async void OnRangeClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string value }) return;
        var km = double.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        if (km > 0 && userPosition == null)
        {
            // Se necesita la ubicación: se pide igual que con "Cerca de mí".
            try
            {
                var location = await DeviceLocation.GetAsync();
                if (location.Latitude is < 3.7 or > 4.9 || location.Longitude is < -74.6 or > -73.9)
                { await DisplayAlert("Alcance", "Tu ubicación está fuera del área de Bogotá; se muestran todos los reportes.", "OK"); return; }
                ShowUserLocation(location);
            }
            catch (Exception ex) { await DisplayAlert("Ubicación", ex.Message, "OK"); return; }
        }
        rangeKm = km;
        Render();
    }
    private void UpdateRangeChoices()
    {
        foreach (var button in RangeChoices.Children.OfType<Button>())
        {
            var selected = double.Parse((string)button.CommandParameter, System.Globalization.CultureInfo.InvariantCulture) == rangeKm;
            button.BackgroundColor = CivicVisuals.Resource(selected ? "BrandPrimary" : "SurfaceLow");
            button.TextColor = selected ? Colors.White : CivicVisuals.Resource("OnSurface");
        }
        RangeHint.Text = userPosition == null ? "Elige un alcance o toca «Cerca de mí» para ver primero los reportes cercanos."
            : rangeKm > 0 ? $"Reportes a menos de {rangeKm:0} km de ti, del más cercano al más lejano." : "Toda la ciudad, del más cercano al más lejano.";
    }
    private void CenterOn(List<PedestrianReport> matches)
    {
        if (matches.Count == 1)
        {
            var only = SphericalMercator.FromLonLat(matches[0].Longitude, matches[0].Latitude);
            CenterMap(new MPoint(only.x, only.y), 5);
            return;
        }
        var a = SphericalMercator.FromLonLat(matches.Min(r => r.Longitude), matches.Min(r => r.Latitude));
        var b = SphericalMercator.FromLonLat(matches.Max(r => r.Longitude), matches.Max(r => r.Latitude));
        var span = Math.Max(b.x - a.x, b.y - a.y);
        var width = Math.Max(CityMap.Width, 300);
        CenterMap(new MPoint((a.x + b.x) / 2, (a.y + b.y) / 2), Math.Clamp(span * 1.6 / width, 2, 40));
    }
    private async void OnSearchFocused(object? sender, FocusEventArgs e)
    {
        if (ReportSheet.Position != MapSheetPosition.Peek) await ReportSheet.MoveToAsync(MapSheetPosition.Peek);
    }
    private void OnZoomInClicked(object? sender, EventArgs e) => CityMap.Map.Navigator.ZoomIn();
    private void OnZoomOutClicked(object? sender, EventArgs e) => CityMap.Map.Navigator.ZoomOut();
    private void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(e.NewTextValue) && searchPin != null) { CityMap.Map.Layers.Remove(searchPin); searchPin = null; }
        Render();
        _ = SuggestAsync(e.NewTextValue ?? "");
    }

    // ---- Sugerencias de búsqueda ----
    private async Task SuggestAsync(string text)
    {
        suggestCancellation?.Cancel();
        var query = text.Trim();
        if (query.Length < 3 || !SearchEntry.IsFocused) { HideSuggestions(); return; }
        var cancellation = suggestCancellation = new CancellationTokenSource();
        try { await Task.Delay(400, cancellation.Token); } catch (TaskCanceledException) { return; } // Espera a que deje de escribir.
        var matches = Filtered().OrderByDescending(r => r.CreatedAt).Take(3).ToList();
        ShowSuggestions(matches, [], loading: true);
        var places = await PlaceSearch.SuggestAsync(query, cancellation.Token);
        if (cancellation.IsCancellationRequested) return;
        ShowSuggestions(matches, places, loading: false);
    }
    private void ShowSuggestions(List<PedestrianReport> matches, IReadOnlyList<PlaceSuggestion> places, bool loading)
    {
        SuggestionsList.Children.Clear();
        if (matches.Count > 0)
        {
            SuggestionsList.Children.Add(SectionLabel("Reportes"));
            foreach (var report in matches)
                SuggestionsList.Children.Add(SuggestionRow("⚑", report.Description, report.Address, async () => await ChooseReportSuggestionAsync(report)));
        }
        SuggestionsList.Children.Add(SectionLabel("Lugares y direcciones"));
        if (loading) SuggestionsList.Children.Add(HintLabel("Buscando…"));
        else if (places.Count == 0) SuggestionsList.Children.Add(HintLabel("Sin sugerencias. Pulsa buscar en el teclado para intentarlo de todas formas."));
        foreach (var place in places)
            SuggestionsList.Children.Add(SuggestionRow("📍", place.Title, place.Subtitle, async () => await ChoosePlaceAsync(place.Latitude, place.Longitude, place.Title)));
        SuggestionsCard.IsVisible = true;
    }
    private static Label SectionLabel(string text) => new() { Text = text.ToUpperInvariant(), FontFamily = "InterSemiBold", FontSize = 10,
        TextColor = CivicVisuals.Resource("Outline"), Margin = new Thickness(8, 6, 8, 2) };
    private static Label HintLabel(string text) => new() { Text = text, FontFamily = "JakartaRegular", FontSize = 12,
        TextColor = CivicVisuals.Resource("OnSurfaceVariant"), Margin = new Thickness(8, 4) };
    private static View SuggestionRow(string icon, string title, string subtitle, Func<Task> onTap)
    {
        var row = new Grid { ColumnDefinitions = { new(new GridLength(26)), new(GridLength.Star) }, ColumnSpacing = 6, Padding = new Thickness(8, 6), MinimumHeightRequest = 44 };
        row.Add(new Label { Text = icon, FontSize = 15, VerticalOptions = LayoutOptions.Center, HorizontalTextAlignment = TextAlignment.Center });
        row.Add(new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center, Children = {
            new Label { Text = title, FontFamily = "JakartaSemiBold", FontSize = 13, TextColor = CivicVisuals.Resource("OnSurface"), MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation },
            new Label { Text = subtitle, FontSize = 11, TextColor = CivicVisuals.Resource("OnSurfaceVariant"), MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation } } }, 1);
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await onTap();
        row.GestureRecognizers.Add(tap);
        SemanticProperties.SetDescription(row, $"{title}, {subtitle}");
        return row;
    }
    private void HideSuggestions()
    {
        suggestCancellation?.Cancel();
        SuggestionsCard.IsVisible = false;
        SuggestionsList.Children.Clear();
    }
    private async Task ChooseReportSuggestionAsync(PedestrianReport report)
    {
        HideSuggestions();
        SearchEntry.Unfocus();
        selectedId = report.Id;
        ShowSelected(report);
        var point = SphericalMercator.FromLonLat(report.Longitude, report.Latitude);
        CenterMap(new MPoint(point.x, point.y), 5);
        await ReportSheet.MoveToAsync(MapSheetPosition.Half);
    }
    /// <summary>Lleva el mapa a un lugar (sugerencia o geocodificador) y pone un marcador rojo.</summary>
    private async Task ChoosePlaceAsync(double latitude, double longitude, string label)
    {
        HideSuggestions();
        SearchEntry.Unfocus();
        var point = SphericalMercator.FromLonLat(longitude, latitude);
        if (searchPin != null) CityMap.Map.Layers.Remove(searchPin);
        searchPin = new MemoryLayer { Name = "Búsqueda", Features = new[] { new GeometryFeature {
            Geometry = new NetTopologySuite.Geometries.Point(point.x, point.y),
            Styles = { new SymbolStyle { Fill = new Mapsui.Styles.Brush(Mapsui.Styles.Color.FromArgb(255, 220, 38, 38)), SymbolScale = .7 } } } } };
        CityMap.Map.Layers.Add(searchPin);
        CenterMap(new MPoint(point.x, point.y), 3);
        CityMap.Map.Refresh();
        SetNotice($"Mostrando «{label}» en el mapa (marcador rojo).");
        await ReportSheet.MoveToAsync(MapSheetPosition.Peek);
    }
    private void SetNotice(string? text) { CommunityNotice.Text = text ?? ""; CommunityNotice.IsVisible = !string.IsNullOrEmpty(text); }
    private void SetSheetNotice(string? text) { SheetConnectionNotice.Text = text ?? ""; SheetConnectionNotice.IsVisible = !string.IsNullOrEmpty(text); }

    // ---- Ubicación inicial ----
    // Si la persona ya dio permiso de ubicación, el mapa empieza en su posición; si no, se queda en Bogotá sin pedir permiso al abrir.
    private async Task CenterOnUserIfAllowedAsync()
    {
        try
        {
            if (await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>() != PermissionStatus.Granted) return;
            var location = await Geolocation.Default.GetLastKnownLocationAsync()
                ?? await Geolocation.Default.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(6)));
            if (location == null || focusRequested || selected != null) return;
            if (location.Latitude is < 3.7 or > 4.9 || location.Longitude is < -74.6 or > -73.9) return;
            ShowUserLocation(location);
            Render();
        }
        catch (Exception) { /* La ubicación inicial es opcional. */ }
    }
    private void ShowUserLocation(Location location)
    {
        userPosition = location;
        var point = SphericalMercator.FromLonLat(location.Longitude, location.Latitude);
        CenterMap(new MPoint(point.x, point.y), 5);
        if (userLocation != null) CityMap.Map.Layers.Remove(userLocation);
        userLocation = new MemoryLayer { Name = "Tu ubicación", Features = new[] { new GeometryFeature {
            Geometry = new NetTopologySuite.Geometries.Point(point.x, point.y),
            Styles = { new SymbolStyle { Fill = new Mapsui.Styles.Brush(Mapsui.Styles.Color.Blue), SymbolScale = .5 } } } } };
        CityMap.Map.Layers.Add(userLocation);
    }
    private async void OnChipTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Border tapped || tapped.Parent is not HorizontalStackLayout row) return;
        var index = row.Children.IndexOf(tapped);
        category = new[] { "Todos", "Iluminación", "Accesibilidad", "Aceras", "Cruces", "Obras", "Punto seguro" }[index];
        UpdateChips(tapped);
        Render();
        if (ReportSheet.Position == MapSheetPosition.Peek) await ReportSheet.MoveToAsync(MapSheetPosition.Half);
    }
    private void UpdateChips(Border selectedChip)
    {
        foreach (var child in FilterChips.Children.OfType<Border>())
        {
            var selected = child == selectedChip;
            child.BackgroundColor = (Microsoft.Maui.Graphics.Color)Application.Current!.Resources[selected ? "BrandPrimary" : "SurfaceLowest"];
            if (child.Content is HorizontalStackLayout contents)
            {
                foreach (var label in contents.Children.OfType<Label>()) label.TextColor = selected ? Colors.White : CivicVisuals.Resource("OnSurface");
                var index = FilterChips.Children.IndexOf(child);
                var appearance = index == 0 ? (Icon: "ui_compass", Tone: CivicTone.Blue) : CivicVisuals.Category(new[] { "Todos", "Iluminación", "Accesibilidad", "Aceras", "Cruces", "Obras", "Punto seguro" }[index]);
                foreach (var image in contents.Children.OfType<Microsoft.Maui.Controls.Image>()) image.Source = selected ? $"{appearance.Icon}_white.png" : CivicVisuals.IconSource(appearance.Icon, appearance.Tone);
            }
        }
    }
    private void CenterMap(MPoint point, double resolution)
    {
        pendingCenter = point;
        pendingResolution = resolution;
        ApplyPendingCenter();
    }
    private void ApplyPendingCenter()
    {
        if (pendingCenter == null || CityMap.Width <= 0 || CityMap.Height <= 0) return;
        CityMap.Map.Navigator.CenterOnAndZoomTo(pendingCenter, pendingResolution);
        pendingCenter = null;
    }
    private async void OnNearMeClicked(object? sender, EventArgs e)
    {
        try
        {
            var location = await DeviceLocation.GetAsync();
            if (location.Latitude is < 3.7 or > 4.9 || location.Longitude is < -74.6 or > -73.9)
            {
                await DisplayAlert("Cerca de mí", "Tu ubicación está fuera del área de Bogotá. Puedes explorar la ciudad usando el mapa.", "OK");
                return;
            }
            ShowUserLocation(location);
            Render();
            var nearest = Filtered()
                .Select(r => new { Report = r, Km = Location.CalculateDistance(location, r.Latitude, r.Longitude, DistanceUnits.Kilometers) })
                .Where(x => x.Km <= 30).OrderBy(x => x.Km).FirstOrDefault();
            ShowSelected(nearest?.Report);
            CityMap.Map.Refresh();
            await ReportSheet.MoveToAsync(MapSheetPosition.Half);
        }
        catch (Exception ex) { await DisplayAlert("Ubicación", ex.Message, "OK"); }
    }
}
