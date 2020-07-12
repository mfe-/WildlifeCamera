using System.Collections.Generic;
using System.ComponentModel;
using Windows.Devices.Enumeration;
using Windows.UI.Xaml.Controls;

// The Content Dialog item template is documented at https://go.microsoft.com/fwlink/?LinkId=234238

namespace WildlifeCamera
{
    public sealed partial class SelectDeviceDialog : ContentDialog, INotifyPropertyChanged
    {
        private readonly IEnumerable<DeviceInformation> _deviceInformation;

        public SelectDeviceDialog(IEnumerable<DeviceInformation> deviceInformation)
        {
            InitializeComponent();
            _deviceInformation = deviceInformation;
            SelectedDeviceInformation = null;
            Loaded += SelectDeviceDialog_LoadedAsync;
        }

        private void SelectDeviceDialog_LoadedAsync(object sender, Windows.UI.Xaml.RoutedEventArgs e)
        {
            _deviceListBox.ItemsSource = _deviceInformation;
        }

        private void ContentDialog_PrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
            SelectedDeviceInformation = (DeviceInformation)_deviceListBox.SelectedItem;
        }

        private void ContentDialog_SecondaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
            SelectedDeviceInformation = (DeviceInformation)_deviceListBox.SelectedItem;
        }

        private DeviceInformation _SelectedDeviceInformation;
        public DeviceInformation SelectedDeviceInformation
        {
            get { return _SelectedDeviceInformation; }
            set { SetProperty(ref _SelectedDeviceInformation, value, nameof(SelectedDeviceInformation)); }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
        private bool SetProperty<T>(ref T field, T value, string propertyName)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }
}
