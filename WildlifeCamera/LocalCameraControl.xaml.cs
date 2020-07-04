using Get.the.solution.Image.Contract;
using Get.the.solution.Image.Manipulation.Service.UWP;
using Image.Operation;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using Unity;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Networking;
using Windows.Networking.Connectivity;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace WildlifeCamera
{
    public sealed partial class LocalCameraControl : UserControl
    {
        private readonly IUnityContainer _UnityContainer;
        private readonly SettingsService _SettingsService;
        private readonly MediaCaptureService _mediaCaptureService;
        private readonly ILoggerService _loggerService;

        public Windows.UI.Xaml.Controls.Image ImageControl
        {
            get
            {
                return imageControl;
            }
        }
        public Windows.UI.Xaml.Controls.CaptureElement CaptureControl
        {
            get
            {
                return CapturePreviewControl;
            }
        }

        public LocalCameraControl()
        {
            this.InitializeComponent();
            _UnityContainer = (Application.Current as App).UnityContainer;
            _SettingsService = _UnityContainer.Resolve<SettingsService>();
            _mediaCaptureService = _UnityContainer.Resolve<MediaCaptureService>();
            _loggerService = _UnityContainer.Resolve<ILoggerService>();
            DataContextChanged += LocalCameraControl_DataContextChanged;
        }

        private void LocalCameraControl_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        {
            LocalHostnames = GetLocalIps();
        }

        public async Task SetImageControl(SoftwareBitmap bitmapBGRA8)
        {
            var source = new SoftwareBitmapSource();
            await source.SetBitmapAsync(bitmapBGRA8);
            // Set the source of the Image control
            imageControl.Source = source;
        }
        /// <summary>
        /// Starts the preview and adjusts it for for rotation and mirroring after making a request to keep the screen on and unlocks the UI
        /// </summary>
        /// <returns></returns>
        public async Task StartPreviewAsync()
        {
            _loggerService.LogEvent("StartPreviewAsync");

            // Register to listen for media property changes
            //_systemMediaControls.PropertyChanged += SystemMediaControls_PropertyChanged;

            // Set the preview source in the UI and mirror it if necessary
            CapturePreviewControl.Source = _mediaCaptureService.MediaCapture;
            CapturePreviewControl.FlowDirection = FlowDirection.LeftToRight;

            // Start the preview
            await _mediaCaptureService.MediaCapture.StartPreviewAsync();

            // Initialize the preview to the current orientation

            {
                var props = _mediaCaptureService.MediaCapture.VideoDeviceController.GetMediaStreamProperties(MediaStreamType.VideoPreview);
                await _mediaCaptureService.MediaCapture.SetEncodingPropertiesAsync(MediaStreamType.VideoPreview, props, null);
            }
        }


        private bool startImageJob = false;

        public void StopImageJob()
        {
            startImageJob = !startImageJob;
            //todo during stopping /disposing StartimageJob can accessing image objects which are disposed.
            //return a task in StopImageJob which returns the function only when the while loop is finished
        }
        private async Task StartImageJobAsync()
        {
            startImageJob = true;
            TimeSpan timeSpan;

            TimeSpan.TryParse(_SettingsService.JobTimeDelayTimeSpan, out timeSpan);

            //editpixel action
            do
            {
                SoftwareBitmap bitmapBGRA8 = await _mediaCaptureService.TakePictureAsync(
                    softwareBitmap => ImageFileServiceExtensions.EditPixels(softwareBitmap, ImageOperations.ToGrayScale));
                await SetImageControl(bitmapBGRA8);

                var storageFile = await FileService.GenerateStorageFile();
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
                bitmapBGRA8.SaveSoftwareBitmapToStorageFile(storageFile);
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed

                await Task.Delay(timeSpan);
            }
            while (startImageJob);
        }
        private void Button_StartStopClick(object sender, RoutedEventArgs e)
        {
            if (startImageJob)
            {
                StopImageJob();
            }
            else
            {
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
                StartImageJobAsync();
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
            }

        }
        private async void Button_TakePictureClickAsync(object sender, RoutedEventArgs e)
        {
            //modifySoftwareBitmapAction EditPixel
            SoftwareBitmap softwareBitmap = await _mediaCaptureService.TakePictureAsync();
            await SetImageControl(softwareBitmap);
            var storageFile = await FileService.GenerateStorageFile();
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
            softwareBitmap.SaveSoftwareBitmapToStorageFile(storageFile);
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
        }

        private IEnumerable<HostName> _LocalHostnames;
        public IEnumerable<HostName> LocalHostnames
        {
            get { return _LocalHostnames; }
            set { SetProperty(ref _LocalHostnames, value, nameof(LocalHostnames)); }
        }
        private IEnumerable<HostName> GetLocalIps()
        {
            foreach (HostName localHostName in NetworkInformation.GetHostNames())
            {
                if (localHostName.IPInformation != null)
                {
                    yield return localHostName;
                }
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
