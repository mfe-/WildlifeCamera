using Get.the.solution.Image.Contract;
using Get.the.solution.Image.Manipulation.Contract;
using Get.the.solution.Image.Manipulation.Service.UWP;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        private readonly WildService _wildService;
        private readonly CoreDispatcher _coreDispatcher;

        public SocketServerService(ILoggerService loggerService, SettingsService settingsService,
            MediaCaptureService mediaCaptureService, WildService wildService, CoreDispatcher coreDispatcher)
        {
            this._loggerService = loggerService;
            this._settingsService = settingsService;
            this._mediaCaptureService = mediaCaptureService;
            this._wildService = wildService;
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
                    if (request == Consts.TakePicture)
                    {
                        await _coreDispatcher.RunAsync(CoreDispatcherPriority.Normal, async () =>
                        {
                            try
                            {
                                _loggerService?.LogEvent($"{nameof(SocketServerService)} recieved {request}");
                                SoftwareBitmap softwareBitmap = await _mediaCaptureService.TakePictureAsync();
                                IRandomAccessStream randomAccessStream = await softwareBitmap.ToRandomAccesStreamAsync();
                                var stream = randomAccessStream.AsStreamForRead();
                                taskCompletionSource.TrySetResult(stream);
                            }
                            catch (Exception e)
                            {
                                taskCompletionSource.SetException(e);
                            }
                        });
                    }
                    else if(request == Consts.TakeReferencePicture)
                    {
                        await _coreDispatcher.RunAsync(CoreDispatcherPriority.Normal, async () =>
                        {
                            try
                            {
                                _loggerService?.LogEvent($"{nameof(SocketServerService)} recieved {request}");

                                _loggerService?.LogEvent($"{nameof(SocketServerService)} start {nameof(_wildService.SetStandard_deviationAsync)}");
                                List<double> Standard_deviationList = await _wildService.SetStandard_deviationAsync(TimeSpan.FromSeconds(10));
                                _settingsService.StandardDeviationThreshold = (Standard_deviationList.Max() + 2).ToString();

                                _loggerService?.LogEvent($"{nameof(SocketServerService)} set {nameof(_settingsService.StandardDeviationThreshold)}",
                                    new Dictionary<string, string>() { { nameof(_settingsService.StandardDeviationThreshold), _settingsService.StandardDeviationThreshold } });
                                IRandomAccessStream randomAccessStream = await _wildService.ReferenceSoftwareBitmap.ToRandomAccesStreamAsync();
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
                    imageStream.Position = 0;

                    byte[] buffer = new byte[128000]; //128kByte
                    Stream outputStream = args.Socket.OutputStream.AsStreamForWrite();
                    BinaryWriter streamWriter = new BinaryWriter(outputStream);

                    int read;
                    while ((read = await imageStream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                    {
                        streamWriter.Write(buffer, 0, read);
                        streamWriter.Flush();
                    }
                    ////signal the end of the transmission
                    //streamWriter.Write(Environment.NewLine);
                    //streamWriter.Flush();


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
