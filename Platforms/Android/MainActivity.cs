using Android.App;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.View;

namespace BogoMaps
{
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            if (Window == null) return;
            // Barra de estado clara, del mismo color que la cabecera, con iconos oscuros.
#pragma warning disable CA1422 // SetStatusBarColor sigue funcionando en las versiones soportadas.
            Window.SetStatusBarColor(Android.Graphics.Color.ParseColor("#FAF8FF"));
#pragma warning restore CA1422
            WindowCompat.GetInsetsController(Window, Window.DecorView).AppearanceLightStatusBars = true;
        }
    }
}
