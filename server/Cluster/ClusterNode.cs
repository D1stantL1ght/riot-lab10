using System;

namespace DistributedSystem.Server.Cluster
{
    public class ClusterNode
    {
        public int Id { get; }
        public NodeStatus Status { get; private set; } = NodeStatus.AVAILABLE;
        public NodeRole Role { get; private set; } = NodeRole.FOLLOWER;
        public DateTime LastHeartbeat { get; private set; } = DateTime.UtcNow;

        public ClusterNode(int id) { Id = id; }

        public bool IsAvailable => Status == NodeStatus.AVAILABLE;

        public void Fail()
        {
            Status = NodeStatus.FAILED;
            Role = NodeRole.FOLLOWER;
            ClusterLogger.Log($"{Name} -> FAILED");
        }

        public void Restore()
        {
            Status = NodeStatus.AVAILABLE;
            Role = NodeRole.FOLLOWER;
            LastHeartbeat = DateTime.UtcNow;
            ClusterLogger.Log($"{Name} -> AVAILABLE");
        }

        public void BecomeLeader()
        {
            Role = NodeRole.LEADER;
            ClusterLogger.Log($"{Name} -> LEADER");
        }

        public void BecomeFollower()
        {
            if (Role == NodeRole.LEADER)
                ClusterLogger.Log($"{Name} -> FOLLOWER");
            Role = NodeRole.FOLLOWER;
        }

        public void Touch() => LastHeartbeat = DateTime.UtcNow;

        public string Name => $"Node {Id}";

        public override string ToString() => $"{Name} [{Status}, {Role}]";
    }
}