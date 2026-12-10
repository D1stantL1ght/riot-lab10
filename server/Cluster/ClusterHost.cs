namespace DistributedSystem.Server.Cluster
{
    public static class ClusterHost
    {
        public static Cluster Cluster { get; private set; }

        public static void Initialize()
        {
            Cluster = new Cluster(5);
        }
    }
}