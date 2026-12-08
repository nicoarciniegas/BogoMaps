using BogoMaps.Controls;
using BogoMaps.Models;
using BogoMaps.Services;
namespace BogoMaps.Pages;
public partial class DetallePuntoPage : BogoMaps.Controls.StitchPage, IQueryAttributable
{
    private string? id;
    private PedestrianReport? report;
    private bool updating;
    public DetallePuntoPage() => InitializeComponent();
    public void ApplyQueryAttributes(IDictionary<string, object> query) => id = query.TryGetValue("id", out var value) ? value.ToString() : null;
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        report = null;
        Gallery.SetPhotos([]);
        NoPhoto.IsVisible = true;
        NoPhotoLabel.Text = "Sin evidencia fotográfica";
        ReportTitle.Text = AddressLabel.Text = StatusLabel.Text = DetailsLabel.Text = EvidenceLabel.Text = "";
        ReportDetailViews.FillAssessments(AssessmentChips, null);
        DetailConnectionNotice.IsVisible = false;
        ActionsRow.IsEnabled = false;
        ResolvedBtn.IsVisible = false;
        try
        {
            report = await ReportData.Instance.GetAsync(id ?? "");
            if (report == null) { await DisplayAlert("Reporte", "Este reporte no está disponible.", "OK"); await Shell.Current.GoToAsync(".."); return; }
            Render();
            await LoadPhotosAsync(report);
        }
        catch (Exception ex) { await DisplayAlert("Reporte", ex is CommunityException or FirebaseAuthException ? ex.Message : "No fue posible cargar el reporte.", "OK"); }
    }
    private async Task LoadPhotosAsync(PedestrianReport shown)
    {
        Gallery.Caption = shown.Address;
        if (ReportPhotos.Local(shown).Count == 0 && shown.IsShared) NoPhotoLabel.Text = "Buscando fotos…";
        var photos = await ReportPhotos.ForDisplayAsync(shown);
        if (report?.Id != shown.Id) return; // Se abrió otro reporte mientras se buscaban.
        Gallery.SetPhotos(photos);
        NoPhoto.IsVisible = photos.Count == 0;
        NoPhotoLabel.Text = "Sin evidencia fotográfica";
        EvidenceLabel.Text = photos.Count == 0 ? "" : photos.Count == 1 ? "Toca la foto para verla completa." : $"{photos.Count} fotos. Desliza o usa las flechas; toca para verlas completas.";
        EvidenceLabel.IsVisible = photos.Count > 0;
    }
    private void Render()
    {
        if (report == null) return;
        // Solo se muestran avisos que requieren atención (sin conexión, copia local); no los de "actualizado".
        DetailConnectionNotice.Text = report.IsShared && ReportData.Instance.NoticeIsWarning ? ReportData.Instance.Notice : "";
        DetailConnectionNotice.IsVisible = DetailConnectionNotice.Text.Length > 0;
        ReportTitle.Text = report.Description;
        AddressLabel.Text = report.Address;
        StatusLabel.Text = (report.IsDemo ? "EJEMPLO FICTICIO · " : "") + report.Summary;
        ReportDetailViews.FillAssessments(AssessmentChips, report);
        DetailsLabel.Text = $"Reportado el {report.CreatedAt.ToLocalTime():dd MMM yyyy · HH:mm}\n{(report.Anonymous ? "Anónimo" : report.IsShared ? "Reporte comunitario" : "Guardado en este celular")}" +
            (report.ConfirmedAt.HasValue ? $"\nLo confirmaste el {report.ConfirmedAt.Value.ToLocalTime():dd MMM · HH:mm}" : "");
        ActionsRow.IsEnabled = !updating;
        ReportDetailViews.StyleAction(GuardarBtn, report.Saved ? "ui_save_green.png" : "ui_save_blue.png", report.Saved ? "Guardado" : "Guardar", active: report.Saved);
        ReportDetailViews.StyleAction(ConfirmarBtn, report.Confirmed ? "ui_check_green.png" : "ui_check.png", report.Confirmed ? "Confirmado" : "Confirmar", active: report.Confirmed);
        ConfirmarBtn.IsEnabled = !report.Confirmed;
        ReportDetailViews.StyleAction(FlagBtn, "ui_flag_red.png", "Reportar", danger: true);
        // Reportar contenido solo aplica a publicaciones de otras cuentas.
        var canFlag = report.IsShared && AuthenticationService.Instance.Current != null && report.OwnerId != AuthenticationService.Instance.Current.UserId;
        FlagBtn.IsVisible = canFlag;
        Grid.SetColumnSpan(ConfirmarBtn, canFlag ? 1 : 2);
        ResolvedBtn.IsVisible = !report.IsShared || report.OwnerId == AuthenticationService.Instance.Current?.UserId;
        ResolvedBtn.Text = report.Resolved ? "Reabrir reporte" : "Marcar como solucionado";
    }
    private async Task<bool> UpdateAsync(string action)
    {
        if (report == null || updating) return false;
        updating = true;
        Content.IsEnabled = false;
        try { report = await ReportData.Instance.ChangeAsync(report, action); return true; }
        catch (Exception ex) { await DisplayAlert("No se confirmó el cambio", ex is CommunityException or FirebaseAuthException or InvalidOperationException ? ex.Message : "No fue posible guardar el cambio. Revisa la conexión.", "OK"); return false; }
        finally { updating = false; Content.IsEnabled = true; Render(); }
    }
    private async void OnGuardarClicked(object? sender, EventArgs e) => await UpdateAsync("save");
    private async void OnConfirmarClicked(object? sender, EventArgs e) => await UpdateAsync("confirm");
    private async void OnResolvedClicked(object? sender, EventArgs e) => await UpdateAsync("resolve");
    private async void OnFlagClicked(object? sender, EventArgs e)
    {
        var reason = await DisplayActionSheet("¿Por qué reportas este contenido?", "Cancelar", null, FirestoreReportClient.FlagReasons);
        if (reason == null || !FirestoreReportClient.FlagReasons.Contains(reason)) return;
        if (await UpdateAsync("flag:" + reason)) await DisplayAlert("Gracias", ReportData.Instance.Notice, "OK");
    }
    // Abre Reportar con el lugar, la categoría y la gravedad de este punto para contar cómo está ahora.
    private async void OnReportarCambioClicked(object? sender, EventArgs e)
    {
        if (report != null) ReportarPage.StartUpdate(report);
        await Shell.Current.GoToAsync("//reportar");
    }
    private async void OnViewMapClicked(object? sender, EventArgs e)
    {
        if (report != null) await Shell.Current.GoToAsync($"//explorar?reportId={report.Id}");
    }
    private async void OnDirectionsClicked(object? sender, EventArgs e)
    {
        if (report == null) return;
        try { await Microsoft.Maui.ApplicationModel.Map.Default.OpenAsync(report.Latitude, report.Longitude, new MapLaunchOptions { Name = report.Address, NavigationMode = NavigationMode.Walking }); }
        catch (Exception) { await DisplayAlert("Indicaciones", "No hay una aplicación de mapas disponible.", "OK"); }
    }
}
