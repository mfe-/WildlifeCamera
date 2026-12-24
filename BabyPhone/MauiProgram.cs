using Microsoft.Extensions.Logging;

using Microsoft.Extensions.Logging;
using CommunityToolkit.Maui;
using WebRTCme.Middleware;
using ZXing.Net.Maui.Controls;

namespace BabyPhone;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .UseBarcodeReader()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
			});

        builder.ConfigureMauiHandlers(handlers =>
        {
            handlers.AddHandler(typeof(Media), typeof(MediaHandler));
        });

        var webRtcMiddleware = CrossWebRtcMiddlewareMaui.Current;
        builder.Services.AddSingleton(webRtcMiddleware.WebRtc);
        builder.Services.AddSingleton(webRtcMiddleware);
        builder.Services.AddMauiMiddleware();
        builder.Services.AddSingleton<RtcMediaService>();
        builder.Services.AddSingleton<PairingService>();
        builder.Services.AddSingleton<LocalSignalingService>();

#if DEBUG
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
