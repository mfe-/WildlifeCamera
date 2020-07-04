using Get.the.solution.Image.Contract;
using Get.the.solution.Image.Manipulation.Service.UWP;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using Unity;
using Windows.Graphics.Imaging;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace WildlifeCamera
{
    public sealed partial class RemoteCameraControl : UserControl, INotifyPropertyChanged
    {
        private readonly IUnityContainer _UnityContainer;
        private readonly SettingsService _SettingsService;
        private readonly MediaCaptureService _mediaCaptureService;
        private readonly ILoggerService _loggerService;

        public RemoteCameraControl()
        {
            this.InitializeComponent();
            _UnityContainer = (Application.Current as App).UnityContainer;
            _SettingsService = _UnityContainer.Resolve<SettingsService>();
            _mediaCaptureService = _UnityContainer.Resolve<MediaCaptureService>();
            _loggerService = _UnityContainer.Resolve<LoggerService>();
            DataContextChanged += RemoteCameraControl_DataContextChanged;
        }
        public SettingsService SettingsService
        {
            get { return _SettingsService; }
        }

        private void RemoteCameraControl_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        {

        }
        private async Task SetImageControl(SoftwareBitmap bitmapBGRA8)
        {
            SoftwareBitmapSource softwareBitmapSource = new SoftwareBitmapSource();
            await softwareBitmapSource.SetBitmapAsync(bitmapBGRA8);
            // Set the source of the Image control
            remoteImageControl.Source = softwareBitmapSource;
        }
        private async void ButtonSendCommand_ClickAsync(object sender, RoutedEventArgs e)
        {
            SocketClientService socketClientService = new SocketClientService(_loggerService);
            MemoryStream memoryStream = await socketClientService.StartClient(_SettingsService.RemoteServerIp, _SettingsService.RemoteServerPortnumber);
            if (memoryStream != null)
            {
                SoftwareBitmap softwareBitmap = await memoryStream.MemoryStreamToSoftwareBitmapAsync();
                await SetImageControl(softwareBitmap);
                var storageFile = await FileService.GenerateStorageFile();
                await softwareBitmap.SaveSoftwareBitmapToStorageFile(storageFile);
                memoryStream.Dispose();
            }
            else
            {
                _loggerService?.LogEvent($"{nameof(socketClientService.StartClient)} returned a memoryStream which is null");
            }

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
