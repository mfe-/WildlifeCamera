using Get.the.solution.Image.Manipulation.Service.UWP;
using Get.the.solution.UWP.XAML.Converter;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using Unity;
using Windows.Foundation.Metadata;
using Windows.System.Display;
using Windows.UI.Core;
using Windows.UI.Popups;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

// The Blank Page item template is documented at https://go.microsoft.com/fwlink/?LinkId=402352&clcid=0x409

namespace WildlifeCamera
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class MainPage : Page, INotifyPropertyChanged
    {
        private IUnityContainer _UnityContainer;
        private SettingsService _SettingsService;
        private MediaCaptureService _mediaCaptureService;
        private LoggerService _loggerService;
        private SocketServerService _socketServerService;
        private WildService _wildService;
        // Prevent the screen from sleeping while the camera is running
        private readonly DisplayRequest _displayRequest = new DisplayRequest();

        public MainPage()
        {
            this.InitializeComponent();

            //get services
            _UnityContainer = (Application.Current as App).UnityContainer;
            _SettingsService = _UnityContainer.Resolve<SettingsService>();
            _mediaCaptureService = _UnityContainer.Resolve<MediaCaptureService>();
            _loggerService = _UnityContainer.Resolve<LoggerService>();
            _socketServerService = _UnityContainer.Resolve<SocketServerService>();
            _wildService = _UnityContainer.Resolve<WildService>();
            Loaded += MainPage_Loaded;
            Application.Current.Suspending += Current_SuspendingAsync;
            Application.Current.Resuming += Current_ResumingAsync;
            Window.Current.VisibilityChanged += Current_VisibilityChanged;

            if (ApiInformation.IsTypePresent("Windows.Phone.UI.Input.HardwareButtons"))
            {
                //HardwareButtons.CameraHalfPressed += HardwareButtons_CameraHalfPressed;
                //HardwareButtons.CameraPressed += HardwareButtons_CameraPressed;
            }
        }
        private void Current_VisibilityChanged(object sender, VisibilityChangedEventArgs e)
        {
            //await CleanupCameraAsync();
            if (!e.Visible)
            {
                _wildService.StopImageJob();
                _socketServerService?.Dispose();
            }

        }
        public SettingsService SettingsService
        {
            get
            {
                return _SettingsService;
            }
        }
        private async void MainPage_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                //set datacontex
                DataContext = this;
                _localCameraPivotItem.DataContext = _localCameraControl;
                _settingsPivotItem.DataContext = _settingsControl;
                _remoteCameraPivotItem.DataContext = _remoteCameraControl;

                SetBackGroundColor();
                _SettingsService.PropertyChanged += SettingsService_PropertyChanged;

                if (String.IsNullOrEmpty(_SettingsService.CameraSourceDeviceId))
                {
                    SelectDeviceDialog selectDeviceDialog = new SelectDeviceDialog(await _mediaCaptureService.GetDevicesAsync());
                    await selectDeviceDialog.ShowAsync();
                    if (selectDeviceDialog.SelectedDeviceInformation != null)
                    {
                        _SettingsService.CameraSourceDeviceId = selectDeviceDialog.SelectedDeviceInformation.Id;
                    }
                }
                if(!String.IsNullOrEmpty(_SettingsService.CameraSourceDeviceId))
                {
                    //camera stuff
                    await _mediaCaptureService.InitializeCameraAsync(_SettingsService.CameraSourceDeviceId);
                    // Prevent the device from sleeping while the preview is running
                    _displayRequest.RequestActive();
                    await _localCameraControl.StartPreviewAsync();
                }

                //start server
                await _socketServerService.StartServer();
            }
            catch (ArgumentException ex)
            {
                _loggerService.LogException(ex);
                MessageDialog dialog = new MessageDialog(ex.Message, "Information");
                await dialog.ShowAsync();
            }
            catch (UnauthorizedAccessException ua)
            {
                _loggerService.LogException(ua);
                MessageDialog dialog = new MessageDialog("Camera Access Denied. ", "Information");
                await dialog.ShowAsync();
                await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:privacy-webcam"));
            }
        }
        private void Pivot_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _settingsControl.LogHistory = _loggerService.LogHistory;
        }

        private void SettingsService_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SettingsService.DefaultBackgroundColor))
            {
                SetBackGroundColor();
            }
        }

        private void SetBackGroundColor()
        {
            try
            {
                Background = (Brush)new HexStringToSolidColorBrushConverter().Convert(_SettingsService.DefaultBackgroundColor, typeof(Brush), null, null);
            }
            catch (Exception e)
            {
                _loggerService.LogException(e);
            }
        }
        public void ProcessOCR()
        {

            //using (var engine = new TesseractEngine(@"./tessdata", "eng", EngineMode.Default))
        }

        protected override async void OnNavigatedFrom(NavigationEventArgs e)
        {
            await CleanupAsync();
        }
        private async void Current_SuspendingAsync(object sender, Windows.ApplicationModel.SuspendingEventArgs e)
        {
            await CleanupAsync();
        }
        private async void Current_ResumingAsync(object sender, object e)
        {
            await _mediaCaptureService.InitializeCameraAsync(_SettingsService.CameraSourceDeviceId);
            // Prevent the device from sleeping while the preview is running
            _displayRequest.RequestActive();
            await _localCameraControl.StartPreviewAsync();
            _socketServerService?.Dispose();
        }
        private async Task CleanupAsync()
        {
            try
            {
                _wildService.StopImageJob();
                _localCameraControl.ImageControl.ClearValue(Windows.UI.Xaml.Controls.Image.SourceProperty);

                _mediaCaptureService?.MediaCapture?.StopPreviewAsync();

                await _mediaCaptureService?.CleanupCameraAsync();

                _localCameraControl.CaptureControl.Source = null;
                if (_displayRequest != null)
                {
                    _displayRequest.RequestRelease();
                }
                _socketServerService?.Dispose();
            }
            catch (Exception e)
            {
                _loggerService?.LogException(e);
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
