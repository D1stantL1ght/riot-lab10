using System;
using System.Net.Sockets;
using System.Text;

namespace DistributedSystem.Client
{
    public class Client
    {
        private TcpClient _tcpClient;
        private NetworkStream _stream;
        private readonly string _serverIp;
        private readonly int _serverPort;
        private readonly TimeSpan _clockOffset;

        public Client(string serverIp = "127.0.0.1", int serverPort = 8888, TimeSpan? clockOffset = null)
        {
            _serverIp = serverIp;
            _serverPort = serverPort;
            _clockOffset = clockOffset ?? TimeSpan.Zero;
        }

        public TimeSpan ClockOffset => _clockOffset;

        public DateTime GetLocalTime() => DateTime.UtcNow + _clockOffset;

        public bool Connect()
        {
            try
            {
                _tcpClient = new TcpClient(_serverIp, _serverPort);
                _stream = _tcpClient.GetStream();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public string Send(string json)
        {
            try
            {
                if (_tcpClient == null || !_tcpClient.Connected)
                {
                    if (!Connect())
                        return "{\"success\":false,\"message\":\"Сервер недоступен\"}";
                }

                byte[] bytes = Encoding.UTF8.GetBytes(json);
                _stream.Write(bytes, 0, bytes.Length);

                byte[] buffer = new byte[8192];
                int read = _stream.Read(buffer, 0, buffer.Length);
                string response = Encoding.UTF8.GetString(buffer, 0, read);

                Disconnect();

                return response;
            }
            catch
            {
                Disconnect();
                return "{\"success\":false,\"message\":\"Ошибка сети\"}";
            }
        }

        public void Disconnect()
        {
            try
            {
                _stream?.Close();
                _tcpClient?.Close();
            }
            catch { }
            finally
            {
                _stream = null;
                _tcpClient = null;
            }
        }
    }
}