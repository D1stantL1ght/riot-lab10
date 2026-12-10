using System;
using Microsoft.Data.SqlClient;

namespace DistributedSystem.Server
{
    public static class Db
    {
        private static string GetConnStr(string key, string db)
            => Environment.GetEnvironmentVariable(key)
               ?? $"Server=localhost;Database={db};Integrated Security=True;TrustServerCertificate=True;";

        public static readonly DbNode Primary = new DbNode(
            "Primary",
            GetConnStr("ConnectionStrings__Primary", "RIOT"));

        public static readonly DbNode Replica = new DbNode(
            "Replica",
            GetConnStr("ConnectionStrings__Replica", "RIOT_REPLICA"));

        public static SqlConnection Open() => Primary.Open();
    }
}