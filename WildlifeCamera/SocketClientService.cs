using Get.the.solution.Image.Contract;
using System;
using System.Collections.Generic;
using System.IO;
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
        public async Task<MemoryStream> StartClient(string ip, string port)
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
                    string request = "TakePicture";
                    using (Stream outputStream = streamSocket.OutputStream.AsStreamForWrite())
                    {
                        using (var streamWriter = new StreamWriter(outputStream))
                        {
                            await streamWriter.WriteLineAsync(request);
                            await streamWriter.FlushAsync();
                        }
                    }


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
                            byte[] b = Convert.FromBase64String(resp);
                            memoryStream.Write(b, 0, b.Length);
                        }
                    }
                    while (!finished);

                    streamReader.Dispose();
                    inputStream.Dispose();
                }
                _loggerService.LogEvent("client closed its socket");
                return memoryStream;
            }
            catch (Exception ex)
            {
                SocketErrorStatus webErrorStatus = SocketError.GetStatus(ex.GetBaseException().HResult);
                _loggerService?.LogException((webErrorStatus.ToString() != "Unknown" ? webErrorStatus.ToString() : ex.Message), ex);
            }
            return null;
        }
    }
}
