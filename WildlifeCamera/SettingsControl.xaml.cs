using Unity;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace WildlifeCamera
{
    public sealed partial class SettingsControl : UserControl
    {
        private IUnityContainer _UnityContainer;
        private SettingsService _SettingsService;
        public SettingsControl()
        {
            this.InitializeComponent();
            Loaded += SettingsControl_Loaded;
        }

        private void SettingsControl_Loaded(object sender, RoutedEventArgs e)
        {
            _UnityContainer = (Application.Current as App).UnityContainer;
            _SettingsService = _UnityContainer.Resolve<SettingsService>();
        }
    }
}