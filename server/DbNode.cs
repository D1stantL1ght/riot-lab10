using System;
using Microsoft.Data.SqlClient;

namespace DistributedSystem.Server
{
    public enum NodeState { AVAILABLE, UNAVAILABLE }

    public class DbNode
    {
        public string Name { get; }
        public string ConnectionString { get; }

        public bool SimulatedFailure { get; set; }

        public DbNode(string name, string connectionString)
        {
            Name = name;
            ConnectionString = connectionString;
        }

        public SqlConnection Open()
        {
            if (SimulatedFailure)
                throw new InvalidOperationException($"{Name}: имитация отказа (SimulatedFailure)");

            var conn = new SqlConnection(ConnectionString);
            conn.Open();
            return conn;
        }

        public NodeState CheckState()
        {
            if (SimulatedFailure) return NodeState.UNAVAILABLE;
            try
            {
                using var c = new SqlConnection(ConnectionString);
                c.Open();
                return NodeState.AVAILABLE;
            }
            catch
            {
                return NodeState.UNAVAILABLE;
            }
        }
    }
}