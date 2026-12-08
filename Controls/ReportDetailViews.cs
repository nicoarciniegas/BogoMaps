using BogoMaps.Models;

namespace BogoMaps.Controls;

/// <summary>Piezas compartidas por el detalle del reporte (panel de Explorar y página de Detalle).</summary>
public static class ReportDetailViews
{
    /// <summary>Muestra solo Iluminación y Flujo de personas como chips; si ninguna está evaluada, una línea "Sin valoraciones".</summary>
    public static void FillAssessments(Layout container, PedestrianReport? report)
    {
        container.Children.Clear();
        if (report == null) return;
        var items = new[] { ("💡", "Iluminación", report.Lighting), ("👥", "Flujo de personas", report.Flow) }
            .Where(x => x.Item3 is { Length: > 0 } && x.Item3 != "Sin evaluar").ToList();
        if (items.Count == 0)
        {
            container.Children.Add(new Label { Text = "Sin valoraciones", FontFamily = "JakartaRegular", FontSize = 12, TextColor = CivicVisuals.Resource("OnSurfaceVariant") });
            return;
        }
        foreach (var (icon, name, value) in items)
        {
            var tone = CivicVisuals.Assessment(value);
            var chip = new Border { BackgroundColor = CivicVisuals.Surface(tone), StrokeThickness = 0, Padding = new Thickness(10, 5), Margin = new Thickness(0, 0, 6, 6),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 999 },
                Content = new Label { Text = $"{icon} {value}", FontFamily = "JakartaSemiBold", FontSize = 12, TextColor = CivicVisuals.Ink(tone) } };
            SemanticProperties.SetDescription(chip, $"{name}: {value}");
            container.Children.Add(chip);
        }
    }

    /// <summary>Aplica el aspecto de un botón de acción compacto (icono + una palabra).</summary>
    public static void StyleAction(Button button, string icon, string text, bool active = false, bool danger = false)
    {
        button.Text = text;
        button.ImageSource = icon;
        button.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 6);
        button.FontFamily = "InterSemiBold";
        button.FontSize = 12;
        button.CornerRadius = 12;
        button.HeightRequest = 44;
        button.Padding = new Thickness(4, 0);
        button.BackgroundColor = CivicVisuals.Resource(danger ? "ErrorContainer" : active ? "SecondaryContainer" : "PrimaryFixed");
        button.TextColor = CivicVisuals.Resource(danger ? "OnErrorContainer" : active ? "OnSecondaryContainer" : "BrandPrimaryDark");
    }
}
