using BogoMaps.Controls;
using BogoMaps.Models;
namespace BogoMaps.Services;

public static class ReportCards
{
    private static Style Style(string name) => (Style)Application.Current!.Resources[name];
    /// <param name="distanceKm">Si se indica, las tarjetas se ordenan por distancia y muestran "a 350 m".</param>
    public static void Fill(VerticalStackLayout container, IEnumerable<PedestrianReport> reports, Func<PedestrianReport, Task>? onSelect = null,
        Func<PedestrianReport, double>? distanceKm = null)
    {
        container.Children.Clear();
        var ordered = distanceKm == null ? reports.OrderByDescending(r => r.CreatedAt) : reports.OrderBy(distanceKm).ThenByDescending(r => r.CreatedAt);
        foreach (var report in ordered)
        {
            var row = new Grid { ColumnSpacing = 12, ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
            var category = CivicVisuals.Category(report.Category);
            row.Add(new IconBadge { Icon = category.Icon, Tone = category.Tone });
            row.Add(new VerticalStackLayout { Spacing = 4, Children = {
                new Label { Text = (report.IsDemo && !report.Description.StartsWith("[Prueba]") ? "[Prueba] " : "") + report.Description, Style = Style("BogoLabel"), FontSize = 13 },
                new Label { Text = report.Address, Style = Style("BogoBodySm"), FontSize = 11 },
                new Label { Text = (distanceKm == null ? "" : FormatDistance(distanceKm(report)) + " · ") + $"{report.Category} · {report.CreatedAt.ToLocalTime():dd MMM}", Style = Style("BogoBodySm"), FontSize = 10 } } }, 1);
            var body = new VerticalStackLayout { Spacing = 10, Children = { row } };
            var photos = ReportPhotos.Local(report);
            if (photos.Count > 0)
            {
                var gallery = new PhotoGallery { HeightRequest = 130, CornerRadius = 12, Caption = report.Address };
                gallery.SetPhotos(photos);
                body.Children.Add(gallery);
            }
            var tone = CivicVisuals.State(report.Resolved, report.Severity);
            var state = new Border { BackgroundColor = CivicVisuals.Surface(tone), StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 }, Padding = new Thickness(8, 4),
                HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Center,
                Content = new Label { Text = report.Resolved ? "Solucionado" : $"Activo · {report.Severity}", TextColor = CivicVisuals.Ink(tone), FontFamily = "InterSemiBold", FontSize = 10 } };
            var button = new Button { Text = "Ver detalle →", FontFamily = "InterSemiBold", FontSize = 11,
                HorizontalOptions = LayoutOptions.Start, Padding = new Thickness(12, 0), HeightRequest = 36, MinimumHeightRequest = 36,
                CornerRadius = 10, TextColor = Color.FromArgb("#004AC6"), BackgroundColor = Color.FromArgb("#EAEDFF") };
            button.Clicked += async (_, _) =>
            {
                if (onSelect != null) await onSelect(report);
                else await Shell.Current.GoToAsync($"detalle?id={report.Id}");
            };
            var footer = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 6 };
            footer.Add(state); footer.Add(button, 1);
            body.Children.Add(footer);
            container.Children.Add(new Border { Style = Style("BogoCard"), Content = body });
        }
        if (container.Children.Count == 0)
            container.Children.Add(new Border { Style = Style("BogoCard"), BackgroundColor = Color.FromArgb("#EAEDFF"),
                Content = new VerticalStackLayout { Spacing = 8, Children = {
                    new IconBadge { Icon = "ui_compass", Tone = CivicTone.Blue },
                    new Label { Text = "Tu próxima caminata empieza aquí", Style = Style("BogoH2") },
                    new Label { Text = "No hay reportes en esta selección. Añade uno desde Reportar o cambia el filtro.", Style = Style("BogoBodySm") } } } });
    }
    public static string FormatDistance(double km) => km < 1 ? $"a {Math.Max(10, Math.Round(km * 1000 / 10) * 10):0} m" : $"a {km:0.#} km";
}
