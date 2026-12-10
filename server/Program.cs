using System;
using DistributedSystem.Server.Cluster;
using DistributedSystem.Server.PubSub;

namespace DistributedSystem.Server
{
    class Program
    {
        static void Main()
        {
            var appMode = Environment.GetEnvironmentVariable("APP_MODE") ?? "default";
            Console.WriteLine($"Application mode: {appMode}");
            Console.WriteLine();

            Console.WriteLine("Сервер доставки еды");
            Console.WriteLine();

            PubSubHost.Initialize();
            Console.WriteLine("Pub/Sub инициализирован: Broker-1, Broker-2, Publisher, 4 подписчика");

            ClusterHost.Initialize();
            Console.WriteLine("Cluster инициализирован: 5 узлов");
            Console.WriteLine();

            int port = int.TryParse(Environment.GetEnvironmentVariable("SERVER_PORT"), out var p) ? p : 8888;

            var server = new Server(port);
            server.Start();
        }
    }
}