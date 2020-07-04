using Get.the.solution.Image.Contract;
using Get.the.solution.Image.Manipulation.Service.UWP;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;
using Windows.UI.Core;

namespace WildlifeCamera
{
    public class SocketServerService : IDisposable
    {
        private readonly ILoggerService _loggerService;
        private readonly SettingsService _settingsService;
        private readonly MediaCaptureService _mediaCaptureService;
        private readonly CoreDispatcher _coreDispatcher;

        public SocketServerService(ILoggerService loggerService, SettingsService settingsService, MediaCaptureService mediaCaptureService, CoreDispatcher coreDispatcher)
        {
            this._loggerService = loggerService;
            this._settingsService = settingsService;
            this._mediaCaptureService = mediaCaptureService;
            this._coreDispatcher = coreDispatcher;
        }

        private StreamSocketListener _streamSocketListener;
        public async Task StartServer()
        {
            try
            {
                _streamSocketListener = new StreamSocketListener();

                // The ConnectionReceived event is raised when connections are received.
                _streamSocketListener.ConnectionReceived += ServerStreamSocketListener_ConnectionReceivedAsync;

                // Start listening for incoming TCP connections on the specified port. You can specify any port that's not currently in use.
                await _streamSocketListener.BindServiceNameAsync(_settingsService.LocalServerPortnumber);
                _loggerService.LogEvent("server is listening...",
                    new Dictionary<string, string>() { { nameof(SettingsService.LocalServerPortnumber), _settingsService.LocalServerPortnumber } });
            }
            catch (Exception ex)
            {
                Windows.Networking.Sockets.SocketErrorStatus webErrorStatus = Windows.Networking.Sockets.SocketError.GetStatus(ex.GetBaseException().HResult);
                _loggerService.LogException(webErrorStatus.ToString() != "Unknown" ? webErrorStatus.ToString() : ex.Message, ex);
            }
        }

        private readonly List<StreamSocketListener> senderList = new List<StreamSocketListener>();

        private async void ServerStreamSocketListener_ConnectionReceivedAsync(StreamSocketListener sender, StreamSocketListenerConnectionReceivedEventArgs args)
        {
            try
            {
                if (!senderList.Contains(sender))
                {
                    senderList.Add(sender);
                }
                using (DataReader reader = new DataReader(args.Socket.InputStream))
                {
                    string request = "";

                    using (var streamReader = new StreamReader(args.Socket.InputStream.AsStreamForRead()))
                    {
                        request = await streamReader.ReadLineAsync();
                    }

                    //if client send a take picture command
                    TaskCompletionSource<Stream> taskCompletionSource = new TaskCompletionSource<Stream>();
                    if (request == "TakePicture")
                    {
                        await _coreDispatcher.RunAsync(CoreDispatcherPriority.Normal, async () =>
                        {
                            try
                            {
                                SoftwareBitmap softwareBitmap = await _mediaCaptureService.TakePictureAsync();
                                IRandomAccessStream randomAccessStream = await softwareBitmap.SoftwareBitmapToRandomAccesStreamAsync();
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
                    _loggerService.LogEvent($"server received the request: {request}", new Dictionary<string, string>()
                { { nameof(imagebase64), imagebase64 } });
                    int imagelengt = imagebase64.Length;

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


                    _loggerService.LogEvent(string.Format("server sent back the response: \"{0}\"", request));



                    _loggerService.LogEvent("server closed its socket");
                }
            }
            catch (Exception e)
            {
                _loggerService?.LogException(e);
            }
        }

        public void Dispose()
        {
            foreach (var senderSocket in senderList)
            {
                senderSocket.Dispose();
            }
            if (_streamSocketListener != null)
            {
                _streamSocketListener.ConnectionReceived -= ServerStreamSocketListener_ConnectionReceivedAsync;
            }
            _streamSocketListener?.Dispose();
            _streamSocketListener = null;
        }
    }
}
