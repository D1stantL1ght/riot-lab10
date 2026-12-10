using System;

namespace DistributedSystem.Server.Cluster
{
    public static class ClusterLogger
    {
        public static void Log(string message)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {message}");
        }

        public static void LogElection(string message) => Log($"[ELECTION] {message}");
        public static void LogConsensus(string message) => Log($"[CONSENSUS] {message}");
        public static void LogHeartbeat(string message) => Log($"[HEARTBEAT] {message}");
    }
}