using Android.Gms.Ads;
using BogoMaps.Controls;
using Microsoft.Maui.Handlers;

namespace BogoMaps;

/// <summary>Crea el AdView nativo de Google Mobile Ads para <see cref="AdBannerHost"/>.</summary>
public sealed class AdBannerHandler() : ViewHandler<AdBannerHost, AdView>(ViewMapper)
{
    protected override AdView CreatePlatformView()
    {
        var view = new AdView(Context) { AdSize = AdSize.Banner, AdUnitId = VirtualView.AdUnitId };
        view.AdListener = new Listener(VirtualView);
        view.LoadAd(new AdRequest.Builder().Build());
        return view;
    }

    protected override void DisconnectHandler(AdView platformView)
    {
        platformView.Destroy();
        base.DisconnectHandler(platformView);
    }

    private sealed class Listener(AdBannerHost host) : AdListener
    {
        public override void OnAdLoaded() => host.ReportLoad(true);
        public override void OnAdFailedToLoad(LoadAdError error) => host.ReportLoad(false);
    }
}
