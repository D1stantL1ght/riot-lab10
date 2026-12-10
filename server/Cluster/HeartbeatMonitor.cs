using System;
using System.Collections.Generic;

namespace DistributedSystem.Server.Cluster
{
    public class HeartbeatMonitor
    {
        private readonly TimeSpan _timeout;

        public HeartbeatMonitor(TimeSpan? timeout = null)
            => _timeout = timeout ?? TimeSpan.FromSeconds(3);


        public bool Ping(ClusterNode node)
        {
            ClusterLogger.LogHeartbeat($"HEARTBEAT? -> {node.Name}");

            if (!node.IsAvailable)
            {
                ClusterLogger.LogHeartbeat($"{node.Name} -> NO RESPONSE");
                return false;
            }

            node.Touch();
            ClusterLogger.LogHeartbeat($"{node.Name} -> ALIVE");
            return true;
        }

        public TimeSpan SinceLastHeartbeat(ClusterNode node)
            => DateTime.UtcNow - node.LastHeartbeat;    

        public TimeSpan Timeout => _timeout;
    }
}