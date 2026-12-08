using Android.App;
using Android.Gms.Ads;
using Android.Runtime;

namespace BogoMaps
{
    [Application]
    public class MainApplication : MauiApplication
    {
        public MainApplication(IntPtr handle, JniHandleOwnership ownership)
            : base(handle, ownership)
        {
        }

        public override void OnCreate()
        {
            base.OnCreate();
            // Celulares del equipo registrados como dispositivos de prueba: en ellos AdMob muestra anuncios de prueba
            // aunque la app use bloques reales, para no generar clics inválidos. El ID sale en logcat
            // ("Use RequestConfiguration.Builder().setTestDeviceIds(...)") la primera vez que se pide un anuncio.
            MobileAds.RequestConfiguration = new RequestConfiguration.Builder()
                .SetTestDeviceIds(new List<string> { "EECBBAB3DA712B89325349BE311EC189" })
                .Build();
            // Inicializa Google Mobile Ads (AdMob) una sola vez para toda la aplicación.
            MobileAds.Initialize(this);
        }

        protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
    }
}
