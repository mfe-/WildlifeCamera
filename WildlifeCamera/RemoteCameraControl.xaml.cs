using Get.the.solution.Image.Contract;
using Get.the.solution.Image.Manipulation.Contract;
using Get.the.solution.Image.Manipulation.Service.UWP;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Unity;
using Windows.Graphics.Imaging;
using Windows.Networking.Sockets;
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
        private readonly IPageDialogService _pageDialogService;

        public RemoteCameraControl()
        {
            this.InitializeComponent();
            _UnityContainer = (Application.Current as App).UnityContainer;
            _SettingsService = _UnityContainer.Resolve<SettingsService>();
            _mediaCaptureService = _UnityContainer.Resolve<MediaCaptureService>();
            _loggerService = _UnityContainer.Resolve<LoggerService>();
            _pageDialogService = _UnityContainer.Resolve<IPageDialogService>();
            Requestcommands = new List<string>() { Consts.TakePicture, Consts.TakeReferencePicture };
            SelectedCommand = Requestcommands.FirstOrDefault();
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

        private bool _RequestProcessing = false;
        public bool RequestProcessing
        {
            get { return _RequestProcessing; }
            set { SetProperty(ref _RequestProcessing, value, nameof(RequestProcessing)); }
        }

        private List<string> _Requestcommands;
        public List<string> Requestcommands
        {
            get { return _Requestcommands; }
            set { SetProperty(ref _Requestcommands, value, nameof(Requestcommands)); }
        }

        private String _SelectedCommand;
        public String SelectedCommand
        {
            get { return _SelectedCommand; }
            set { SetProperty(ref _SelectedCommand, value, nameof(SelectedCommand)); }
        }
        private SemaphoreSlim semaphoreSlim = new SemaphoreSlim(1, 1);
        private async void ButtonSendCommand_ClickAsync(object sender, RoutedEventArgs e)
        {
            try
            {
                await semaphoreSlim.WaitAsync();
                RequestProcessing = true;
                if (sender is Button button)
                {
                    button.IsEnabled = false;
                }
                string request = SelectedCommand;
                SocketClientService socketClientService = new SocketClientService(_loggerService);
                MemoryStream memoryStream = await socketClientService.StartClient(_SettingsService.RemoteServerIp,
                    _SettingsService.RemoteServerPortnumber, request);
                if (memoryStream != null && memoryStream.Length != 0)
                {
                    SoftwareBitmap softwareBitmap = await memoryStream.ToSoftwareBitmapAsync();
                    await SetImageControl(softwareBitmap);
                    var storageFile = await FileService.GenerateStorageFile();
                    await softwareBitmap.ToStorageFile(storageFile);
                    memoryStream.Dispose();
                }
                else
                {
                    _loggerService?.LogEvent($"{nameof(socketClientService.StartClient)} returned a memoryStream which is null");
                }
            }
            catch (InvalidOperationException ex)
            {
                string message = ex.Message;
                if (message.Contains(SocketErrorStatus.ConnectionTimedOut.ToString()))
                {
                    message = $"{ex.Message}. Make sure the device is reachable from within your network with the given ip adress and port.";
                }
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
                _pageDialogService.ShowAsync(message);
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
            }
            finally
            {
                if (sender is Button button)
                {
                    button.IsEnabled = true;
                }
                RequestProcessing = false;
                semaphoreSlim.Release();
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
