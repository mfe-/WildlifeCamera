namespace BabyPhone;

public partial class AboutPage : ContentPage
{
	public AboutPage()
	{
		InitializeComponent();
		AppVersionLabel.Text = $"Version {Microsoft.Maui.ApplicationModel.AppInfo.VersionString}";
	}
}
