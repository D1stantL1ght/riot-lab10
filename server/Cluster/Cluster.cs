using System;
using System.Collections.Generic;
using System.Linq;

namespace DistributedSystem.Server.Cluster
{
    public class Cluster
    {
        private readonly object _lock = new object();

        public List<ClusterNode> Nodes { get; }
        public ClusterNode Leader { get; private set; }
        public HeartbeatMonitor Heartbeat { get; }

        public Cluster(int size = 5, TimeSpan? heartbeatTimeout = null)
        {
            Nodes = Enumerable.Range(1, size).Select(i => new ClusterNode(i)).ToList();
            Heartbeat = new HeartbeatMonitor(heartbeatTimeout);
        }

        public int Majority => Consensus.Majority(Nodes.Count);

        public ClusterNode Find(int id) => Nodes.FirstOrDefault(n => n.Id == id);

        public ClusterNode ElectLeader()
        {
            lock (_lock)
            {
                Leader = LeaderElection.Elect(Nodes);
                return Leader;
            }
        }


        public ClusterNode CheckAndReelectIfNeeded()
        {
            lock (_lock)
            {
                foreach (var n in Nodes.ToList())
                    Heartbeat.Ping(n);

                bool leaderAlive = Leader != null && Leader.IsAvailable;

                if (!leaderAlive)
                {
                    ClusterLogger.Log("Leader failed — new election started");
                    Leader = LeaderElection.Elect(Nodes);
                }
                else
                {
                    ClusterLogger.Log($"Leader {Leader.Name} is alive — no re-election needed");
                }

                return Leader;
            }
        }

        public void FailNode(int id)
        {
            lock (_lock)
            {
                var n = Find(id);
                if (n == null) return;

                n.Fail();

                if (Leader == n || (Leader != null && !Leader.IsAvailable))
                {
                    ClusterLogger.Log($"{n.Name} was LEADER — heartbeat timeout");
                    ClusterLogger.Log("New election started");
                    Leader = LeaderElection.Elect(Nodes);
                }
            }
        }

        public void RestoreNode(int id)
        {
            lock (_lock)
            {
                var n = Find(id);
                if (n == null) return;
                n.Restore();

                if (Leader == null || !Leader.IsAvailable)
                {
                    ClusterLogger.Log("Leader absent — new election started");
                    Leader = LeaderElection.Elect(Nodes);
                }
            }
        }

        public VoteResult Propose(string value, bool voteYesForAll = true)
        {
            lock (_lock)
            {
                if (Leader == null || !Leader.IsAvailable)
                {
                    ClusterLogger.LogConsensus("No active leader — cannot propose");
                    return new VoteResult
                    {
                        Value = value,
                        Majority = Majority,
                        Achieved = false
                    };
                }

                return Consensus.Vote(
                    Nodes, Leader, value,
                    n => n.IsAvailable ? (bool?)voteYesForAll : null);
            }
        }

        public object Snapshot() => new
        {
            LeaderId = Leader?.Id,
            Majority = Majority,
            Nodes = Nodes.Select(n => new
            {
                Id = n.Id,
                Status = n.Status.ToString(),
                Role = n.Role.ToString()
            }).ToList()
        };
    }
}