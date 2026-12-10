using System;
using Microsoft.Data.SqlClient;

namespace DistributedSystem.Server
{
    public static class Replicator
    {
        private static void Log(string evt, string detail = "")
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Replication -- {evt} {detail}");
        }

        public static bool IsReplicaAvailable() =>
            Db.Replica.CheckState() == NodeState.AVAILABLE;

        public static bool ReplicatePortions(int dishId, int primaryPortions)
        {
            Log("START", $"dishId={dishId} portions={primaryPortions}");

            if (!IsReplicaAvailable())
            {
                Log("FAIL", "Replica UNAVAILABLE — изменение будет синхронизировано при Recovery");
                EventLog.ReplicationFailed(dishId, "Replica UNAVAILABLE");
                return false;
            }

            try
            {
                using var conn = Db.Replica.Open();
                using var cmd = new SqlCommand(
                    "UPDATE Dishes SET AvailablePortions = @p WHERE Id = @id", conn);
                cmd.Parameters.AddWithValue("@p", primaryPortions);
                cmd.Parameters.AddWithValue("@id", dishId);
                int n = cmd.ExecuteNonQuery();

                if (n == 0)
                {
                    Log("FAIL", "блюдо не найдено в Replica");
                    EventLog.ReplicationFailed(dishId, "блюдо не найдено в Replica");
                    return false;
                }

                Log("SUCCESS", $"dishId={dishId} -> {primaryPortions}");
                EventLog.ReplicationSuccess(dishId, primaryPortions);
                return true;
            }
            catch (Exception ex)
            {
                Log("FAIL", ex.Message);
                EventLog.ReplicationFailed(dishId, ex.Message);
                return false;
            }
        }

        public static bool FullSync()
        {
            Log("SYNC START (Replica -> Primary, Dishes, full)");

            if (Db.Primary.CheckState() != NodeState.AVAILABLE) { Log("SYNC FAIL", "Primary недоступен"); return false; }
            if (Db.Replica.CheckState() != NodeState.AVAILABLE) { Log("SYNC FAIL", "Replica недоступен"); return false; }

            try
            {
                using var src = Db.Replica.Open();
                using var dst = Db.Primary.Open();
                using var tx = dst.BeginTransaction();

                try
                {
                    var dishes = new System.Collections.Generic.List<(int Id, int RestId, string Name, decimal Price, string Desc, int Portions)>();
                    using (var read = new SqlCommand(
                        "SELECT Id, RestaurantId, Name, Price, Description, AvailablePortions FROM Dishes", src))
                    using (var r = read.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            dishes.Add((
                                r.GetInt32(0),
                                r.GetInt32(1),
                                r.GetString(2),
                                r.GetDecimal(3),
                                r.IsDBNull(4) ? null : r.GetString(4),
                                r.GetInt32(5)
                            ));
                        }
                    }

                    var ids = new System.Collections.Generic.HashSet<int>();
                    foreach (var d in dishes) ids.Add(d.Id);

                    using (var cmd = new SqlCommand(@"
DELETE FROM OrderDishes
WHERE DishId NOT IN (SELECT TRY_CAST(value AS INT) FROM STRING_SPLIT(@ids, ','));", dst, tx))
                    {
                        cmd.Parameters.AddWithValue("@ids", string.Join(",", ids));
                        cmd.ExecuteNonQuery();
                    }

                    using (var cmd = new SqlCommand(@"
DELETE FROM Dishes
WHERE Id NOT IN (SELECT TRY_CAST(value AS INT) FROM STRING_SPLIT(@ids, ','));", dst, tx))
                    {
                        cmd.Parameters.AddWithValue("@ids", string.Join(",", ids));
                        cmd.ExecuteNonQuery();
                    }

                    foreach (var d in dishes)
                    {
                        using var up = new SqlCommand(@"
IF EXISTS (SELECT 1 FROM Dishes WHERE Id=@id)
    UPDATE Dishes SET RestaurantId=@r, Name=@n, Price=@pr, Description=@d, AvailablePortions=@ap WHERE Id=@id;
ELSE
BEGIN
    SET IDENTITY_INSERT Dishes ON;
    INSERT INTO Dishes (Id, RestaurantId, Name, Price, Description, AvailablePortions)
    VALUES (@id, @r, @n, @pr, @d, @ap);
    SET IDENTITY_INSERT Dishes OFF;
END", dst, tx);
                        up.Parameters.AddWithValue("@id", d.Id);
                        up.Parameters.AddWithValue("@r", d.RestId);
                        up.Parameters.AddWithValue("@n", d.Name);
                        up.Parameters.AddWithValue("@pr", d.Price);
                        up.Parameters.AddWithValue("@d", (object)d.Desc ?? DBNull.Value);
                        up.Parameters.AddWithValue("@ap", d.Portions);
                        up.ExecuteNonQuery();
                    }

                    tx.Commit();
                    Log("SYNC SUCCESS", $"Primary обновлён по данным Replica (Dishes={dishes.Count})");
                    return true;
                }
                catch
                {
                    tx.Rollback();
                    throw;
                }
            }
            catch (Exception ex)
            {
                Log("SYNC FAIL", ex.Message);
                return false;
            }
        }

        public static bool SamePortions(out string report)
        {
            report = "";

            if (Db.Primary.CheckState() != NodeState.AVAILABLE ||
                Db.Replica.CheckState() != NodeState.AVAILABLE)
            {
                report = "Сравнение невозможно: один из экземпляров недоступен";
                return false;
            }

            try
            {
                using var p = Db.Primary.Open();
                using var r = Db.Replica.Open();

                using var cp = new SqlCommand("SELECT Id, AvailablePortions FROM Dishes ORDER BY Id", p);
                using var cr = new SqlCommand("SELECT Id, AvailablePortions FROM Dishes ORDER BY Id", r);
                using var rp = cp.ExecuteReader();
                using var rr = cr.ExecuteReader();

                bool same = true;
                var sb = new System.Text.StringBuilder();

                while (rp.Read())
                {
                    if (!rr.Read())
                    {
                        same = false;
                        sb.AppendLine("Replica содержит меньше блюд, чем Primary");
                        break;
                    }

                    int idP = rp.GetInt32(0), apP = rp.GetInt32(1);
                    int idR = rr.GetInt32(0), apR = rr.GetInt32(1);
                    bool eq = idP == idR && apP == apR;

                    sb.AppendLine($"Dish {idP}: Primary={apP}, Replica={apR} {(eq ? "OK" : "MISMATCH")}");
                    if (!eq) same = false;
                }

                if (rr.Read())
                {
                    same = false;
                    sb.AppendLine("Replica содержит больше блюд, чем Primary");
                }

                report = sb.ToString();
                return same;
            }
            catch (Exception ex)
            {
                report = "Ошибка сравнения: " + ex.Message;
                return false;
            }
        }
    }
}