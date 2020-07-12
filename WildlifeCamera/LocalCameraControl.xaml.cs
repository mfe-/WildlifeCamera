using Get.the.solution.Image.Contract;
using Get.the.solution.Image.Manipulation.Contract;
using Get.the.solution.Image.Manipulation.Service.UWP;
using Image.Operation;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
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
        private readonly IPageDialogService _pageDialogService;
        private readonly WildService _wildService;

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
            _loggerService = _UnityContainer.Resolve<LoggerService>();
            _pageDialogService = _UnityContainer.Resolve<IPageDialogService>();
            _wildService = _UnityContainer.Resolve<WildService>();
            DataContextChanged += LocalCameraControl_DataContextChanged;
        }

        private void LocalCameraControl_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        {
            LocalHostnames = GetLocalIps();
        }
        private SoftwareBitmap _softwareBitmap;
        public async Task SetImageControl(SoftwareBitmap bitmapBGRA8)
        {
            _softwareBitmap = bitmapBGRA8;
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

        private void Button_StartStopClick(object sender, RoutedEventArgs e)
        {
            if (_wildService.ImageJobRunning)
            {
                _wildService.StopImageJob();
            }
            else
            {
                TimeSpan timeSpan;
                TimeSpan.TryParse(_SettingsService.JobTimeDelayTimeSpan, out timeSpan);
                double standarddeviationThreshold = double.Parse(_SettingsService.StandardDeviationThreshold);
                ProgressReporter<double> progressReporter = new ProgressReporter<double>((d) => _loggerService?.LogEvent($"{nameof(standarddeviationThreshold)}{d}"));
                var tokenSource2 = new CancellationTokenSource();
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
                Task tas = _wildService.StartImageJobAsync(_ReferenceSoftwareBitmap, timeSpan, standarddeviationThreshold, tokenSource2.Token, progressReporter);
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
            }

        }
        private async void ButtonSubstract_ClickAsync(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_ReferenceSoftwareBitmap == null)
                {
                    await _pageDialogService.ShowAsync("Please take a reference picture");
                    return;
                }
                //create reference picture
                SoftwareBitmap orginalSoftwareBitmap = SoftwareBitmap.Copy(_ReferenceSoftwareBitmap);
                //take a new photo
                SoftwareBitmap softwareBitmap = await _mediaCaptureService.TakePictureAsync();

                var substractOperator = new SubstractOperator();

                var editPixelOperatorList = new List<IEditPixelOperator>()
                {
                    new ToGrayScaleOperator(),
                    substractOperator
                };

                ImageFileServiceExtensions.EditPixels(softwareBitmap, orginalSoftwareBitmap,
                  editPixelOperatorsList: editPixelOperatorList);

                await orginalSoftwareBitmap.ToStorageFile(await FileService.GenerateStorageFile());

                // Set the source of the Image control
                var source = new SoftwareBitmapSource();
                await source.SetBitmapAsync(softwareBitmap);
                imageControlM.Source = source;
                //_SettingsService.StandardDeviationThreshold = substractOperator.Result.ToString();
                subtractTextBlock.Text = substractOperator.Result.ToString();
            }
            catch (Exception ex)
            {
                _loggerService?.LogException(ex);
            }

        }
        private async void Buttongray_ClickAsync(object sender, RoutedEventArgs e)
        {
            if (_softwareBitmap == null)
            {
                await _pageDialogService.ShowAsync("Please take a reference picture");
                return;
            }
            ImageFileServiceExtensions.EditPixels(_softwareBitmap, editPixelOperatorList:
                new List<IEditPixelOperator>() { new ToGrayScaleOperator() });
            await SetImageControl(_softwareBitmap);
        }
        private async void Button_TakePictureClickAsync(object sender, RoutedEventArgs e)
        {
            //modifySoftwareBitmapAction EditPixel
            SoftwareBitmap softwareBitmap = await _mediaCaptureService.TakePictureAsync();
            await SetImageControl(softwareBitmap);
            var storageFile = await FileService.GenerateStorageFile();
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
            softwareBitmap.ToStorageFile(storageFile);
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
        }
        private SoftwareBitmap _ReferenceSoftwareBitmap;
        private async void ButtonTakeReferencePicture_Click(object sender, RoutedEventArgs e)
        {
            if (_softwareBitmap == null)
            {
                await _pageDialogService.ShowAsync("Please take a reference picture");
                return;
            }
            //create reference picture
            _ReferenceSoftwareBitmap = SoftwareBitmap.Copy(_softwareBitmap);
            _ReferenceSoftwareBitmap.EditPixels(ToGrayScaleOperator.ToGrayScale);
        }
        public class ProgressReporter<T> : IProgress<T>
        {
            private readonly Action<T> _action;

            public ProgressReporter(Action<T> action)
            {
                this._action = action;
            }
            public void Report(T value)
            {
                _action?.Invoke(value);
            }
        }
        private readonly SemaphoreSlim semaphoreSlim = new SemaphoreSlim(1, 1);
        private async void ButtonSetStandard_deviation_ClickAsync(object sender, RoutedEventArgs e)
        {
            try
            {
                await semaphoreSlim.WaitAsync();
                IsStandardDeviationRunning = true;
                if (_ReferenceSoftwareBitmap == null)
                {
                    await _pageDialogService.ShowAsync("Please take a reference picture");
                    return;
                }

                void report(double deviation)
                {
                    ButtonSetStandard_deviationTextBlock.Text = $"Current: {deviation}";
                    _loggerService.LogEvent(nameof(_wildService.SetStandard_deviationAsync), new Dictionary<string, string>()
                    {
                        { $"{nameof(deviation) }", deviation.ToString() },
                    });
                }
                IProgress<double> progress = new Progress<double>(report);

                List<double> Standard_deviationList = await _wildService.SetStandard_deviationAsync(TimeSpan.FromSeconds(10), _ReferenceSoftwareBitmap, null, progress);

                _SettingsService.StandardDeviationThreshold = (Standard_deviationList.Max() + 2).ToString();
                ButtonSetStandard_deviationTextBlock.Text = $"Min: {Standard_deviationList.Min()} Max: {Standard_deviationList.Max()} Setting {_SettingsService.StandardDeviationThreshold}";
            }
            catch (Exception ex)
            {
                _loggerService?.LogException(ex);
            }
            finally
            {
                IsStandardDeviationRunning = false;
                semaphoreSlim.Release();
            }
        }

        private bool _IsStandardDeviationRunning;
        public bool IsStandardDeviationRunning
        {
            get { return _IsStandardDeviationRunning; }
            set { SetProperty(ref _IsStandardDeviationRunning, value, nameof(IsStandardDeviationRunning)); }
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

        private async void ButtonSelectCameraSource_Click(object sender, RoutedEventArgs e)
        {

            SelectDeviceDialog selectDeviceDialog = new SelectDeviceDialog(await _mediaCaptureService.GetDevicesAsync());
            await selectDeviceDialog.ShowAsync();
            if (selectDeviceDialog.SelectedDeviceInformation != null)
            {
                _SettingsService.CameraSourceDeviceId = selectDeviceDialog.SelectedDeviceInformation.Id;
            }
            //stop camera
            _mediaCaptureService?.MediaCapture?.StopPreviewAsync();
            await _mediaCaptureService?.CleanupCameraAsync();
            CaptureControl.Source = null;
            //restart with new id
            await _mediaCaptureService.InitializeCameraAsync(_SettingsService.CameraSourceDeviceId);
            // Prevent the device from sleeping while the preview is running
            await StartPreviewAsync();

        }
    }
}
