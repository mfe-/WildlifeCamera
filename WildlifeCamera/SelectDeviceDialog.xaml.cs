using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;
using Windows.UI.Xaml.Controls;

// The Content Dialog item template is documented at https://go.microsoft.com/fwlink/?LinkId=234238

namespace WildlifeCamera
{
    public sealed partial class SelectDeviceDialog : ContentDialog
    {
        public SelectDeviceDialog()
        {
            this.InitializeComponent();
            Loaded += SelectDeviceDialog_LoadedAsync;
        }

        private async void SelectDeviceDialog_LoadedAsync(object sender, Windows.UI.Xaml.RoutedEventArgs e)
        {
            _deviceListBox.ItemsSource = await GetDevicesAsync();
        }

        public async Task<IEnumerable<DeviceInformation>> GetDevicesAsync()
        {
            // Get available devices for capturing pictures
            var allVideoDevices = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture);
            return allVideoDevices.AsEnumerable();
        }

        private void ContentDialog_PrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
            
        }

        private void ContentDialog_SecondaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
        }
    }
}
