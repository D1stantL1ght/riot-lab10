using System.Collections.Generic;
using System.Linq;

namespace DistributedSystem.Server.Cluster
{
    public class VoteResult
    {
        public int Yes { get; set; }
        public int No { get; set; }
        public int NoResponse { get; set; }
        public int Majority { get; set; }
        public bool Achieved { get; set; }
        public string Value { get; set; }
    }

    public static class Consensus
    {
        public static int Majority(int totalNodes) => totalNodes / 2 + 1;

        public static VoteResult Vote(
            IReadOnlyList<ClusterNode> nodes,
            ClusterNode leader,
            string value,
            System.Func<ClusterNode, bool?> yesSelector)
        {
            var result = new VoteResult
            {
                Value = value,
                Majority = Majority(nodes.Count)
            };

            ClusterLogger.LogConsensus($"Leader {leader.Name} -> PROPOSE {value}");

            foreach (var n in nodes)
            {
                bool? vote = yesSelector(n);
                if (vote == null)
                {
                    result.NoResponse++;
                    ClusterLogger.LogConsensus($"{n.Name} -> NO RESPONSE");
                }
                else if (vote.Value)
                {
                    result.Yes++;
                    ClusterLogger.LogConsensus($"{n.Name} -> YES");
                }
                else
                {
                    result.No++;
                    ClusterLogger.LogConsensus($"{n.Name} -> NO");
                }
            }

            ClusterLogger.LogConsensus($"YES = {result.Yes}");
            ClusterLogger.LogConsensus($"Majority = {result.Majority}");

            result.Achieved = result.Yes >= result.Majority;
            ClusterLogger.LogConsensus(result.Achieved
                ? $"CONSENSUS ACHIEVED ({value})"
                : "CONSENSUS NOT ACHIEVED");

            return result;
        }
    }
}