using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;
using Windows.Graphics.Imaging;
using Windows.Media;
using Windows.Media.Capture;
using Windows.Media.MediaProperties;
using Windows.Networking;
using Windows.Networking.Connectivity;
using Windows.Networking.Sockets;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.System.Display;
using Windows.UI.Core;
using Windows.UI.Popups;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;

// The Blank Page item template is documented at https://go.microsoft.com/fwlink/?LinkId=402352&clcid=0x409

namespace App2
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class MainPage : Page
    {
        // MediaCapture and its state variables
        private MediaCapture _mediaCapture;
        // Prevent the screen from sleeping while the camera is running
        private readonly DisplayRequest _displayRequest = new DisplayRequest();
        public MainPage()
        {
            this.InitializeComponent();
            Loaded += MainPage_Loaded;
            Application.Current.Suspending += Current_SuspendingAsync;
            Window.Current.VisibilityChanged += Current_VisibilityChangedAsync;
        }

        private static string PortNumber = "1337";
        private Windows.Networking.Sockets.StreamSocketListener streamSocketListener;
        private async Task StartServer()
        {
            try
            {
                streamSocketListener = new Windows.Networking.Sockets.StreamSocketListener();

                // The ConnectionReceived event is raised when connections are received.
                streamSocketListener.ConnectionReceived += ServerStreamSocketListener_ConnectionReceivedAsync;

                // Start listening for incoming TCP connections on the specified port. You can specify any port that's not currently in use.
                await streamSocketListener.BindServiceNameAsync(PortNumber);
                Debug.WriteLine("server is listening...");
            }
            catch (Exception ex)
            {
                Windows.Networking.Sockets.SocketErrorStatus webErrorStatus = Windows.Networking.Sockets.SocketError.GetStatus(ex.GetBaseException().HResult);
                Debug.WriteLine(webErrorStatus.ToString() != "Unknown" ? webErrorStatus.ToString() : ex.Message);
            }
        }

        private List<StreamSocketListener> senderList = new List<StreamSocketListener>();
        private async void ServerStreamSocketListener_ConnectionReceivedAsync(StreamSocketListener sender, StreamSocketListenerConnectionReceivedEventArgs args)
        {
            using (DataReader reader = new DataReader(args.Socket.InputStream))
            {
                string request = "";

                using (var streamReader = new StreamReader(args.Socket.InputStream.AsStreamForRead()))
                {
                    request = await streamReader.ReadLineAsync();
                }

                //if client send a take picture command
                TaskCompletionSource<Stream> taskCompletionSource = new TaskCompletionSource<Stream>();
                if (request == nameof(TakePicture))
                {
                    await this.Dispatcher.RunAsync(CoreDispatcherPriority.Normal, async () =>
                    {
                        try
                        {
                            SoftwareBitmap softwareBitmap = await TakePictureAsync();
                            IRandomAccessStream randomAccessStream = await SaveAsJpgMemoryStreamAsync(softwareBitmap);
                            var stream = randomAccessStream.AsStreamForRead();
                            taskCompletionSource.TrySetResult(stream);
                        }
                        catch (Exception e)
                        {
                            taskCompletionSource.SetException(e);
                        }
                    });
                }
                Stream imageStream = await taskCompletionSource.Task;
                MemoryStream memoryStream = new MemoryStream();
                imageStream.CopyTo(memoryStream);
                string imagebase64 = Convert.ToBase64String(memoryStream.ToArray());
                imagebase64 = $"{imagebase64}{Environment.NewLine}";
                Debug.WriteLine($"server received the request: {request}");
                int imagelengt = imagebase64.Length;
                Debug.WriteLine($"server sending {imagelengt}");

                Debug.WriteLine($"{Environment.NewLine}{imagebase64}{Environment.NewLine}");
                int position = 0;
                int step = 100;
                Stream outputStream = args.Socket.OutputStream.AsStreamForWrite();
                var streamWriter = new StreamWriter(outputStream);
                do
                {
                    // Echo the request back as the response.

                    int length = position + step;
                    if (length > imagelengt)
                    {
                        int dif = length - imagelengt;
                        step = dif;
                        if ((position + step) > imagelengt)
                        {
                            step = imagelengt - position;
                        }
                    }
                    string requests = imagebase64.Substring(position, step);

                    await streamWriter.WriteLineAsync(requests);
                    await streamWriter.FlushAsync();
                    position += step;
                }
                while (position < imagelengt);
                streamWriter.Dispose();
                outputStream.Dispose();


                Debug.WriteLine(string.Format("server sent back the response: \"{0}\"", request));

                sender.Dispose();

                Debug.WriteLine("server closed its socket");
            }


        }
        private string GetLocalIp()
        {
            var icp = NetworkInformation.GetInternetConnectionProfile();

            foreach (HostName localHostName in NetworkInformation.GetHostNames())
            {
                if (localHostName.IPInformation != null)
                {
                    if (localHostName.Type == HostNameType.Ipv4 && localHostName.ToString().Contains("0"))
                    {
                        return localHostName.ToString();
                    }
                }
            }

            // the ip address
            return "ip not found";
        }
        private async Task StartClient()
        {
            try
            {
                string ip = texBoxIp.Text;
                var hostName = new Windows.Networking.HostName(ip);
                // Create the StreamSocket and establish a connection to the echo server.
                using (var streamSocket = new Windows.Networking.Sockets.StreamSocket())
                {
                    // The server hostname that we will be establishing a connection to. In this example, the server and client are in the same process.

                    await streamSocket.ConnectAsync(hostName, PortNumber);


                    // Send a request to the echo server.
                    string request = nameof(TakePicture);
                    using (Stream outputStream = streamSocket.OutputStream.AsStreamForWrite())
                    {
                        using (var streamWriter = new StreamWriter(outputStream))
                        {
                            await streamWriter.WriteLineAsync(request);
                            await streamWriter.FlushAsync();
                        }
                    }

                    // Read data from the echo server.
                    StringBuilder responseStringBuilder = new StringBuilder();
                    bool finished = false;
                    Stream inputStream = streamSocket.InputStream.AsStreamForRead();
                    StreamReader streamReader = new StreamReader(inputStream);
                    do
                    {

                        string resp = await streamReader.ReadLineAsync();
                        if (String.IsNullOrEmpty(resp))
                        {
                            finished = true;
                        }
                        else
                        {
                            responseStringBuilder.Append(resp);
                        }
                    }
                    while (!finished);

                    streamReader.Dispose();
                    inputStream.Dispose();

                    Debug.WriteLine(string.Format("client received the response: \"{0}\" ", responseStringBuilder));
                    MemoryStream memoryStream = new MemoryStream();
                    byte[] imageByte = Convert.FromBase64String(responseStringBuilder.ToString());
                    memoryStream.Write(imageByte, 0, imageByte.Length);
                   
                    BitmapDecoder bitmapDecoder = await BitmapDecoder.CreateAsync(memoryStream.AsRandomAccessStream());
                    SoftwareBitmap softwareBitmap = await bitmapDecoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
                    await SetImageControl(softwareBitmap);

                }

                Debug.WriteLine("client closed its socket");
            }
            catch (Exception ex)
            {
                Windows.Networking.Sockets.SocketErrorStatus webErrorStatus = Windows.Networking.Sockets.SocketError.GetStatus(ex.GetBaseException().HResult);
                Debug.WriteLine(webErrorStatus.ToString() != "Unknown" ? webErrorStatus.ToString() : ex.Message);
            }
        }
        private async void Button_SendTakePictureCommandToServerAsync(object sender, RoutedEventArgs e)
        {
            await StartClient();
        }
        private async void Current_VisibilityChangedAsync(object sender, VisibilityChangedEventArgs e)
        {
            //await CleanupCameraAsync();
            if (!e.Visible)
            {
                StopImageJob();
                foreach (var senderSocket in senderList)
                {
                    senderSocket.Dispose();
                }
                streamSocketListener?.Dispose();
            }

        }

        private async void MainPage_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                await InitializeCameraAsync();
                await StartPreviewAsync();

                texBoxIp.Text = GetLocalIp();

                await StartServer();
            }
            catch (ArgumentException ex)
            {
                MessageDialog dialog = new MessageDialog(ex.Message, "Information");
                await dialog.ShowAsync();
            }
            catch (UnauthorizedAccessException)
            {
                MessageDialog dialog = new MessageDialog("Camera Access Denied. ", "Information");
                await dialog.ShowAsync();
                bool result = await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:privacy-webcam"));
            }
        }
        /// <summary>
        /// Queries the available video capture devices to try and find one mounted on the desired panel
        /// </summary>
        /// <param name="desiredPanel">The panel on the device that the desired camera is mounted on</param>
        /// <returns>A DeviceInformation instance with a reference to the camera mounted on the desired panel if available,
        ///          any other camera if not, or null if no camera is available.</returns>
        private static async Task<DeviceInformation> FindCameraDeviceByPanelAsync(Windows.Devices.Enumeration.Panel desiredPanel)
        {
            // Get available devices for capturing pictures
            var allVideoDevices = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture);

            // Get the desired camera by panel
            DeviceInformation desiredDevice = allVideoDevices.FirstOrDefault(x => x.EnclosureLocation != null && x.EnclosureLocation.Panel == desiredPanel);

            // If there is no device mounted on the desired panel, return the first device found
            return desiredDevice ?? allVideoDevices.FirstOrDefault();
        }
        private async Task InitializeCameraAsync()
        {
            //todo semaphore
            if (_mediaCapture == null)
            {
                // Attempt to get the back camera if one is available, but use any camera device if not
                var cameraDevice = await FindCameraDeviceByPanelAsync(Windows.Devices.Enumeration.Panel.Back);
                if (cameraDevice == null)
                {
                    Debug.WriteLine("No camera device found!");
                    throw new ArgumentException(nameof(cameraDevice), "No camera device found!");
                }

                // Create MediaCapture and its settings
                _mediaCapture = new MediaCapture();

                // Register for a notification when something goes wrong
                _mediaCapture.Failed += MediaCapture_Failed;

                var settings = new MediaCaptureInitializationSettings
                {
                    VideoDeviceId = cameraDevice.Id,
                    StreamingCaptureMode = StreamingCaptureMode.Video
                };

                // Initialize MediaCapture
                try
                {
                    await _mediaCapture.InitializeAsync(settings);
                }
                catch (UnauthorizedAccessException u)
                {
                    //capability microphone and webcam is required
                    Debug.WriteLine("The app was denied access to the camera");
                    throw;
                }
            }
        }
        private void MediaCapture_Failed(MediaCapture sender, MediaCaptureFailedEventArgs errorEventArgs)
        {
            MessageDialog dialog = new MessageDialog("No camera device found!", "Information");
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
            dialog.ShowAsync();
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
        }
        /// <summary>
        /// Starts the preview and adjusts it for for rotation and mirroring after making a request to keep the screen on and unlocks the UI
        /// </summary>
        /// <returns></returns>
        private async Task StartPreviewAsync()
        {
            Debug.WriteLine("StartPreviewAsync");

            // Prevent the device from sleeping while the preview is running
            _displayRequest.RequestActive();

            // Register to listen for media property changes
            //_systemMediaControls.PropertyChanged += SystemMediaControls_PropertyChanged;

            // Set the preview source in the UI and mirror it if necessary
            PreviewControl.Source = _mediaCapture;
            PreviewControl.FlowDirection = FlowDirection.LeftToRight;

            // Start the preview
            await _mediaCapture.StartPreviewAsync();

            // Initialize the preview to the current orientation

            {
                var props = _mediaCapture.VideoDeviceController.GetMediaStreamProperties(MediaStreamType.VideoPreview);
                await _mediaCapture.SetEncodingPropertiesAsync(MediaStreamType.VideoPreview, props, null);
            }
        }
        private bool startImageJob = false;
        private void StopImageJob()
        {
            startImageJob = !startImageJob;
            //todo during stopping /disposing StartimageJob can accessing image objects which are disposed.
            //return a task in StopImageJob which returns the function only when the while loop is finished
        }
        private async Task StartImageJobAsync()
        {
            startImageJob = true;
            // Get information about the preview
            var previewProperties = _mediaCapture.VideoDeviceController.GetMediaStreamProperties(MediaStreamType.VideoPreview) as VideoEncodingProperties;

            // Create a video frame in the desired format for the preview frame
            VideoFrame videoFrame = new VideoFrame(BitmapPixelFormat.Bgra8, (int)previewProperties.Width, (int)previewProperties.Height);

            do
            {
                SoftwareBitmap bitmapBGRA8 = await TakePicture(videoFrame);
                await SetImageControl(bitmapBGRA8);
#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
                SaveJpgAsFile(bitmapBGRA8);
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed

                await Task.Delay(TimeSpan.FromMilliseconds(500));
            }
            while (startImageJob);
        }

        private async Task SetImageControl(SoftwareBitmap bitmapBGRA8)
        {
            var source = new SoftwareBitmapSource();
            await source.SetBitmapAsync(bitmapBGRA8);
            // Set the source of the Image control
            imageControl.Source = source;
        }

        private async Task<SoftwareBitmap> TakePicture(VideoFrame videoFrame)
        {
            if (_mediaCapture != null)
            {
                VideoFrame snapShot = await _mediaCapture.GetPreviewFrameAsync(videoFrame);
                {
                    // Collect the resulting frame
                    SoftwareBitmap previewSoftwareBitmap = snapShot.SoftwareBitmap;

                    // Add a simple green filter effect to the SoftwareBitmap
                    //EditPixels(previewSoftwareBitmap);

                    SoftwareBitmap bitmapBGRA8 = SoftwareBitmap.Convert(previewSoftwareBitmap,
                        BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
                    return bitmapBGRA8;

                }
            }
            else
            {
                throw new InvalidOperationException($"{nameof(_mediaCapture)} is null. Is cameria initialized?");
            }
        }

        public async Task SaveJpgAsFile(SoftwareBitmap softwareBitmap)
        {
            StorageFile storageFile = await GenerateStorageFile();

            using (IRandomAccessStream stream = await storageFile.OpenAsync(FileAccessMode.ReadWrite))
            {
                using (IRandomAccessStream memoryStream = await SaveAsJpgMemoryStreamAsync(softwareBitmap))
                {
                    await RandomAccessStream.CopyAndCloseAsync(memoryStream, stream);
                }
            }
        }
        public async Task SaveJpgAsFile(IRandomAccessStream imageStream)
        {
            StorageFile storageFile = await GenerateStorageFile();

            using (IRandomAccessStream stream = await storageFile.OpenAsync(FileAccessMode.ReadWrite))
            {
                using (IRandomAccessStream memoryStream = imageStream)
                {
                    await RandomAccessStream.CopyAndCloseAsync(memoryStream, stream);
                }
            }
        }

        private async Task<StorageFile> GenerateStorageFile()
        {
            StorageFolder storageFolder = KnownFolders.PicturesLibrary;
            StorageFile storageFile = await storageFolder.CreateFileAsync($"{DateTime.Now.Year}.{DateTime.Now.Month}.{DateTime.Now.Day}-{DateTime.Now.Minute}.{DateTime.Now.Second}.jpg", CreationCollisionOption.GenerateUniqueName);
            return storageFile;
        }

        public async Task<IRandomAccessStream> SaveAsJpgMemoryStreamAsync(SoftwareBitmap softwareBitmap)
        {
            var stream = new InMemoryRandomAccessStream();

            WriteableBitmap bitmap = new WriteableBitmap(softwareBitmap.PixelWidth, softwareBitmap.PixelHeight);
            softwareBitmap.CopyToBuffer(bitmap.PixelBuffer);

            BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, stream);
            Stream pixelStream = bitmap.PixelBuffer.AsStream();
            byte[] pixels = new byte[pixelStream.Length];
            await pixelStream.ReadAsync(pixels, 0, pixels.Length);

            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
                                (uint)bitmap.PixelWidth,
                                (uint)bitmap.PixelHeight,
                                96,
                                96,
                                pixels);
            await encoder.FlushAsync();
            return stream;
        }

        public void ProcessOCR()
        {

            //using (var engine = new TesseractEngine(@"./tessdata", "eng", EngineMode.Default))
        }

        private unsafe void EditPixels(SoftwareBitmap bitmap)
        {
            // Effect is hard-coded to operate on BGRA8 format only
            if (bitmap.BitmapPixelFormat == BitmapPixelFormat.Bgra8)
            {
                // In BGRA8 format, each pixel is defined by 4 bytes
                const int BYTES_PER_PIXEL = 4;

                using (var buffer = bitmap.LockBuffer(BitmapBufferAccessMode.ReadWrite))
                using (var reference = buffer.CreateReference())
                {
                    // Get a pointer to the pixel buffer
                    byte* data;
                    uint capacity;
                    ((IMemoryBufferByteAccess)reference).GetBuffer(out data, out capacity);

                    // Get information about the BitmapBuffer
                    var desc = buffer.GetPlaneDescription(0);

                    // Iterate over all pixels
                    for (uint row = 0; row < desc.Height; row++)
                    {
                        for (uint col = 0; col < desc.Width; col++)
                        {
                            // 8 bit or 1 byte for one data field 0... 255

                            // Index of the current pixel in the buffer (defined by the next 4 bytes, BGRA8)
                            var currPixel = desc.StartIndex + desc.Stride * row + BYTES_PER_PIXEL * col;

                            ToGrayScale(currPixel, data);

                        }
                    }
                }
            }
        }
        public unsafe void ToGrayScale(long currPixel, byte* data)
        {
            // Read the current pixel information into b,g,r channels (leave out alpha channel)
            var b = data[currPixel + 0]; // Blue
            var g = data[currPixel + 1]; // Green
            var r = data[currPixel + 2]; // Red
            var a = data[currPixel + 3]; // alpha

            //When converting an RGB image to grayscale, we have to take the RGB values for each pixel and make as output a single value 
            //reflecting the brightness of that pixel. 
            //One such approach is to take the average of the contribution from each channel: (R + B + C) / 3.
            //However, since the perceived brightness is often dominated by the green component, a different, more "human-oriented", 
            //method is to take a weighted average, e.g.: 0.3R + 0.59G + 0.11B.

            var gray = 0.3 * r + 0.59 * g + 0.11 * b;

            // Boost the green channel, leave the other two untouched
            data[currPixel + 0] = (byte)Convert.ToInt32(gray);
            data[currPixel + 1] = (byte)Convert.ToInt32(gray);
            data[currPixel + 2] = (byte)Convert.ToInt32(gray);
            data[currPixel + 3] = a;
        }

        protected override async void OnNavigatedFrom(NavigationEventArgs e)
        {
            await CleanupCameraAsync();
        }
        private async void Current_SuspendingAsync(object sender, Windows.ApplicationModel.SuspendingEventArgs e)
        {
            await CleanupCameraAsync();
        }
        private async Task CleanupCameraAsync()
        {
            try
            {
                StopImageJob();
                imageControl.ClearValue(Image.SourceProperty);
                if (_mediaCapture != null)
                {
                    //if (isPreviewing)
                    {
                        await _mediaCapture.StopPreviewAsync();
                    }

                    await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                    {
                        PreviewControl.Source = null;
                        if (_displayRequest != null)
                        {
                            _displayRequest.RequestRelease();
                        }

                        _mediaCapture.Dispose();
                        _mediaCapture = null;
                    });
                }
            }
            catch (Exception e)
            {
                System.Diagnostics.Debug.WriteLine(e);
            }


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
            SoftwareBitmap softwareBitmap = await TakePictureAsync();
            await SetImageControl(softwareBitmap);

#pragma warning disable CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
            SaveJpgAsFile(softwareBitmap);
#pragma warning restore CS4014 // Because this call is not awaited, execution of the current method continues before the call is completed
        }

        private async Task<SoftwareBitmap> TakePictureAsync()
        {
            // Get information about the preview
            var previewProperties = _mediaCapture.VideoDeviceController.GetMediaStreamProperties(MediaStreamType.VideoPreview) as VideoEncodingProperties;

            // Create a video frame in the desired format for the preview frame
            VideoFrame videoFrame = new VideoFrame(BitmapPixelFormat.Bgra8, (int)previewProperties.Width, (int)previewProperties.Height);
            SoftwareBitmap bitmapBGRA8 = await TakePicture(videoFrame);
            return bitmapBGRA8;

        }
    }
}
