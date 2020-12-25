using Get.the.solution.Image.Contract;
using Get.the.solution.Image.Manipulation.Contract;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Networking.Sockets;

namespace WildlifeCamera
{
    public class SocketClientService
    {
        private readonly ILoggerService _loggerService;

        public SocketClientService(ILoggerService loggerService)
        {
            this._loggerService = loggerService;
        }
        public async Task<MemoryStream> StartClient(string ip, string port, string request)
        {
            try
            {
                // Read data from the echo server.
                MemoryStream memoryStream = new MemoryStream();
                var hostName = new Windows.Networking.HostName(ip);
                // Create the StreamSocket and establish a connection to the echo server.
                using (var streamSocket = new Windows.Networking.Sockets.StreamSocket())
                {
                    // The server hostname that we will be establishing a connection to. In this example, the server and client are in the same process.
                    _loggerService.LogEvent("client is starting...", new Dictionary<string, string>() {
                       { nameof(hostName), ip },
                       { nameof(SettingsService.RemoteServerPortnumber),port }
                    });
                    await streamSocket.ConnectAsync(hostName, port, SocketProtectionLevel.PlainSocket);


                    // Send a request to the echo server.
                    using (Stream outputStream = streamSocket.OutputStream.AsStreamForWrite())
                    {
                        using (var streamWriter = new StreamWriter(outputStream))
                        {
                            await streamWriter.WriteLineAsync(request);
                            await streamWriter.FlushAsync();
                        }
                    }

                    Stream inputStream = streamSocket.InputStream.AsStreamForRead();

                    int read;
                    byte[] buffer = new byte[128000]; //128kByte
                    byte[] endSign = Encoding.ASCII.GetBytes(Environment.NewLine);

                    TimeSpan timeoutSpan;
                    if(request == Consts.TakePicture)
                    {
                        timeoutSpan = TimeSpan.FromMilliseconds(1000);
                    }
                    else
                    {
                        timeoutSpan = TimeSpan.FromSeconds(20);
                    }
                    //set timeout - if the server doesn't reply within this time we expect the transmission of the file is finished
                    CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(timeoutSpan);
                    try
                    {
                        while ((read = await inputStream.ReadAsync(buffer, 0, buffer.Length, cancellationTokenSource.Token)) > 0)
                        {
                            memoryStream.Write(buffer, 0, read);
                            memoryStream.Flush();
                            buffer = new byte[128000];
                        }
                    }
                    catch (TaskCanceledException ex)
                    {
                        //timeout
                    }


                    inputStream.Dispose();
                }
                _loggerService.LogEvent("client closed its socket");
                return memoryStream;
            }
            catch (Exception ex)
            {
                SocketErrorStatus webErrorStatus = SocketError.GetStatus(ex.GetBaseException().HResult);
                _loggerService?.LogException(ex);
                throw new InvalidOperationException((webErrorStatus.ToString() != "Unknown" ? $"{ webErrorStatus } to {ip}:{port}" : ex.Message), ex);
            }
        }
    }
}
