namespace BabyPhone;

using Microsoft.Extensions.DependencyInjection;

public partial class MainPage : ContentPage
{
	public MainPage()
	{
		InitializeComponent();
	}

	private async void OnSenderClicked(object? sender, EventArgs e)
	{
		await Navigation.PushAsync(new SenderPage());
	}

	private async void OnReceiverClicked(object? sender, EventArgs e)
	{
		var services = Handler?.MauiContext?.Services
			?? IPlatformApplication.Current?.Services
			?? throw new InvalidOperationException("MAUI services are not available.");
		var signaling = services.GetRequiredService<LocalSignalingService>();
		if (signaling.IsRunning)
			await signaling.StopAsync();
		services.GetRequiredService<RtcMediaService>().StopLocalMedia();
		await Navigation.PushAsync(new ReceiverPage());
	}

	private async void OnAboutClicked(object? sender, EventArgs e)
	{
		await Navigation.PushAsync(new AboutPage());
	}
}
