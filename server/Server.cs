using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DistributedSystem.Server
{
    public class Server
    {
        private TcpListener _listener;
        private readonly int _port;
        private int _clientCounter = 0;

        public Server(int port = 8888)
        {
            _port = port;
        }

        public void Start()
        {
            try
            {
                _listener = new TcpListener(IPAddress.Any, _port);
                _listener.Start();
                Console.WriteLine($"Сервер запущен на порту {_port}");
                Console.WriteLine();

                while (true)
                {
                    var client = _listener.AcceptTcpClient();
                    int clientId = Interlocked.Increment(ref _clientCounter);

                    _ = Task.Run(() => HandleClientAsync(client, clientId));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка сервера: {ex.Message}");
            }
        }

        private async Task HandleClientAsync(TcpClient client, int clientId)
        {
            var taskId = Task.CurrentId;
            var startTime = DateTime.Now;

            try
            {
                using (client)
                using (var stream = client.GetStream())
                {
                    var buffer = new byte[8192];
                    var read = await stream.ReadAsync(buffer, 0, buffer.Length);
                    var request = Encoding.UTF8.GetString(buffer, 0, read);

                    Log($"Client {clientId} -> START | Task #{taskId} | Запрос получен");

                    var response = RequestHandler.Process(request, clientId);

                    var responseBytes = Encoding.UTF8.GetBytes(response);
                    await stream.WriteAsync(responseBytes, 0, responseBytes.Length);

                    var elapsed = (DateTime.Now - startTime).TotalMilliseconds;
                    Log($"Client {clientId} -> END   | Task #{taskId} | {elapsed:F0} ms");
                }
            }
            catch (Exception ex)
            {
                Log($"Client {clientId} -> ERROR | {ex.Message}");
            }
        }

        private static void Log(string message)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {message}");
        }

        public void Stop()
        {
            _listener?.Stop();
        }
    }
}