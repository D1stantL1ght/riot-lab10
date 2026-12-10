using System.Collections.Generic;
using System.Linq;

namespace DistributedSystem.Server.Cluster
{
    public static class LeaderElection
    {
        public static ClusterNode Elect(IReadOnlyList<ClusterNode> nodes)
        {
            ClusterLogger.LogElection("Election started");

            foreach (var n in nodes)
                ClusterLogger.LogElection($"{n.Name} {n.Status}");

            var candidates = nodes.Where(n => n.IsAvailable).ToList();
            if (candidates.Count == 0)
            {
                ClusterLogger.LogElection("No available nodes — election failed");
                return null;
            }

            var winner = candidates.OrderByDescending(n => n.Id).First();

            foreach (var n in nodes)
                n.BecomeFollower();

            winner.BecomeLeader();
            ClusterLogger.LogElection($"{winner.Name} elected as LEADER");

            return winner;
        }
    }
}