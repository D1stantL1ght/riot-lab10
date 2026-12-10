#define WITH_TRANSACTION
//#define WITHOUT_TRANSACTION
#define ERROR_GEN

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Microsoft.Data.SqlClient;
using DistributedSystem.Server.PubSub;

namespace DistributedSystem.Server
{
    public static class BusinessLogic
    {
        private static readonly object _syncLock = new object();

        public static string GetServerTime(JsonElement root)
        {
            int delayMs = 0;
            if (root.TryGetProperty("data", out var data) &&
                data.TryGetProperty("DelayMs", out var delayProp))
            {
                delayMs = delayProp.GetInt32();
            }

            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] TIME_REQUEST получен (DelayMs={delayMs})");

            var serverTime = DateTimeOffset.UtcNow;

            if (delayMs > 0)
            {
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] TIME_REQUEST: задержка {delayMs} ms");
                Thread.Sleep(delayMs);
            }

            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] TIME_RESPONSE: ServerTime = {serverTime:HH:mm:ss.fff} (UTC)");

            return Success("OK", new
            {
                ServerTime = serverTime,
                ServerTicks = serverTime.Ticks
            });
        }

        public static string BookDish(JsonElement root, int clientId, DbNode node)
        {
            var data = root.GetProperty("data");
            int restaurantId = data.GetProperty("RestaurantId").GetInt32();
            int dishId = data.GetProperty("DishId").GetInt32();
            int customerId = data.TryGetProperty("CustomerId", out var c) ? c.GetInt32() : 1;

            bool generateError = false;
#if ERROR_GEN
            if (restaurantId == 0)
            {
                generateError = true;
                restaurantId = 1;
                Console.WriteLine($"[ERROR_GEN] RestaurantId=0 -> локально заменён на 1;");
            }
#endif

            Log(clientId, $"START Reserve на {node.Name}");

            lock (_syncLock)
            {
                Log(clientId, "LOCK");

                using var conn = node.Open();

#if WITH_TRANSACTION
                Console.WriteLine($"[MODE] WITH_TRANSACTION ({node.Name})");

                using var tx = conn.BeginTransaction();
                try
                {
                    Log(clientId, "Check resource");

                    string dishName;
                    int portions;

                    using (var cmd = new SqlCommand(@"
                SELECT Name, AvailablePortions
                FROM Dishes WITH (UPDLOCK, ROWLOCK)
                WHERE Id=@d AND RestaurantId=@r", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@d", dishId);
                        cmd.Parameters.AddWithValue("@r", restaurantId);
                        using var reader = cmd.ExecuteReader();

                        if (!reader.Read())
                        {
                            reader.Close();
                            tx.Rollback();
                            Console.WriteLine("[TX] ROLLBACK — блюдо не найдено");
                            Log(clientId, "FAIL (блюдо не найдено)");
                            Log(clientId, "UNLOCK");
                            return Error("Блюдо не найдено");
                        }

                        dishName = reader.GetString(0);
                        portions = reader.GetInt32(1);
                    }

                    if (portions <= 0)
                    {
                        tx.Rollback();
                        Console.WriteLine("[TX] ROLLBACK — нет порций");
                        Log(clientId, "FAIL (нет порций)");
                        Log(clientId, "UNLOCK");
                        return Error("Нет доступных порций");
                    }

                    Log(clientId, $"видит {portions} порций");

                    Thread.Sleep(1000);

                    using (var cmd = new SqlCommand(@"
                INSERT INTO Orders (CustomerId, RestaurantId, TotalAmount, Status, CreatedAt)
                VALUES (@c, @r, 0, 'Reserved', SYSDATETIME());", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@c", customerId);
                        cmd.Parameters.AddWithValue("@r", restaurantId);
                        cmd.ExecuteNonQuery();
                    }
                    Console.WriteLine("[TX] DML #1 заказ-резерв создан");

                    if (generateError)
                    {
                        Console.WriteLine("[TX] ERROR_GEN — искусственная ошибка между DML #1 и DML #2");
                        throw new Exception("ERROR_GEN: искусственная ошибка между DML #1 и DML #2");
                    }

                    using (var cmd = new SqlCommand(
                        "UPDATE Dishes SET AvailablePortions = AvailablePortions - 1 WHERE Id=@d AND AvailablePortions > 0",
                        conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@d", dishId);
                        if (cmd.ExecuteNonQuery() == 0)
                            throw new Exception($"Порция блюда {dishId} недоступна");
                    }
                    Console.WriteLine("[TX] DML #2 порция списана");

                    tx.Commit();
                    Console.WriteLine("[TX] COMMIT — заказ-резерв и списание зафиксированы");

                    using var chk = new SqlCommand(
                        "SELECT AvailablePortions FROM Dishes WHERE Id=@d", conn);
                    chk.Parameters.AddWithValue("@d", dishId);
                    int remaining = (int)chk.ExecuteScalar();

                    if (node == Db.Primary)
                        Replicator.ReplicatePortions(dishId, remaining);
                    else
                        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Replication -- SKIPPED (операция выполнена на {node.Name})");

                    _ = PubSubHost.PublishAsync(new Event
                    {
                        EventType = "PortionBooked",
                        EntityId = dishId,
                        Data = new Dictionary<string, object>
                        {
                            ["DishName"] = dishName,
                            ["Remaining"] = remaining,
                            ["ClientId"] = clientId,
                            ["Node"] = node.Name
                        }
                    });

                    Log(clientId, $"SUCCESS (осталось {remaining})");
                    Log(clientId, "UNLOCK");

                    return Success($"[{node.Name}] Client {clientId}: порция забронирована!", new
                    {
                        Dish = dishName,
                        Remaining = remaining,
                        ClientId = clientId,
                        Node = node.Name
                    });
                }
                catch (Exception ex)
                {
                    try { tx.Rollback(); } catch { }
                    Console.WriteLine($"[TX] ROLLBACK — изменения отменены: {ex.Message}");
                    Log(clientId, $"FAIL ({ex.Message})");
                    Log(clientId, "UNLOCK");
                    return Error($"Транзакция отменена (ROLLBACK): {ex.Message}");
                }
#else
        Console.WriteLine($"[MODE] WITHOUT_TRANSACTION ({node.Name})");
        try
        {
            Log(clientId, "Check resource");

            string dishName;
            int portions;

            using (var cmd = new SqlCommand(@"
                SELECT Name, AvailablePortions
                FROM Dishes WITH (UPDLOCK, ROWLOCK)
                WHERE Id=@d AND RestaurantId=@r", conn))
            {
                cmd.Parameters.AddWithValue("@d", dishId);
                cmd.Parameters.AddWithValue("@r", restaurantId);
                using var reader = cmd.ExecuteReader();

                if (!reader.Read())
                {
                    Log(clientId, "FAIL (блюдо не найдено)");
                    Log(clientId, "UNLOCK");
                    return Error("Блюдо не найдено");
                }

                dishName = reader.GetString(0);
                portions = reader.GetInt32(1);
            }

            if (portions <= 0)
            {
                Log(clientId, "FAIL (нет порций)");
                Log(clientId, "UNLOCK");
                return Error("Нет доступных порций");
            }

            Log(clientId, $"видит {portions} порций");

            Thread.Sleep(10000);

            using (var cmd = new SqlCommand(@"
                INSERT INTO Orders (CustomerId, RestaurantId, TotalAmount, Status, CreatedAt)
                VALUES (@c, @r, 0, 'Reserved', SYSDATETIME());", conn))
            {
                cmd.Parameters.AddWithValue("@c", customerId);
                cmd.Parameters.AddWithValue("@r", restaurantId);
                cmd.ExecuteNonQuery();
            }
            Console.WriteLine("[NO-TX] DML #1 заказ-резерв создан (не откатится!)");

            if (generateError)
            {
                Console.WriteLine("[NO-TX] ERROR_GEN — искусственная ошибка между DML #1 и DML #2");
                throw new Exception("ERROR_GEN: искусственная ошибка между DML #1 и DML #2");
            }

            using (var cmd = new SqlCommand(
                "UPDATE Dishes SET AvailablePortions = AvailablePortions - 1 WHERE Id=@d AND AvailablePortions > 0",
                conn))
            {
                cmd.Parameters.AddWithValue("@d", dishId);
                if (cmd.ExecuteNonQuery() == 0)
                    throw new Exception($"Порция блюда {dishId} недоступна");
            }
            Console.WriteLine("[NO-TX] DML #2 порция списана");

            using var chk = new SqlCommand(
                "SELECT AvailablePortions FROM Dishes WHERE Id=@d", conn);
            chk.Parameters.AddWithValue("@d", dishId);
            int remaining = (int)chk.ExecuteScalar();

            if (node == Db.Primary)
                Replicator.ReplicatePortions(dishId, remaining);

            _ = PubSubHost.PublishAsync(new Event
            {
                EventType = "PortionBooked",
                EntityId = dishId,
                Data = new Dictionary<string, object>
                {
                    ["DishName"] = dishName,
                    ["Remaining"] = remaining,
                    ["ClientId"] = clientId,
                    ["Node"] = node.Name
                }
            });

            Log(clientId, $"SUCCESS (осталось {remaining})");
            Log(clientId, "UNLOCK");

            return Success($"[{node.Name}] Client {clientId}: порция забронирована!", new
            {
                Dish = dishName,
                Remaining = remaining,
                ClientId = clientId,
                Node = node.Name
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[NO-TX] ERROR без rollback: {ex.Message}");
            Log(clientId, $"FAIL ({ex.Message})");
            Log(clientId, "UNLOCK");
            return Error($"Ошибка: {ex.Message}. Частичные изменения остались в БД!");
        }
#endif
            }
        }
        public static string BookDishUnsafe(JsonElement root, int clientId, DbNode node)
        {
            var data = root.GetProperty("data");
            int restaurantId = data.GetProperty("RestaurantId").GetInt32();
            int dishId = data.GetProperty("DishId").GetInt32();

            Log(clientId, $"START Reserve (UNSAFE) на {node.Name}");

            using var conn = node.Open();

            string dishName;
            int portions;

            using (var cmd = new SqlCommand(@"
                SELECT Name, AvailablePortions
                FROM Dishes
                WHERE Id=@d AND RestaurantId=@r", conn))
            {
                cmd.Parameters.AddWithValue("@d", dishId);
                cmd.Parameters.AddWithValue("@r", restaurantId);
                using var reader = cmd.ExecuteReader();
                if (!reader.Read())
                    return Error("Блюдо не найдено");
                dishName = reader.GetString(0);
                portions = reader.GetInt32(1);
            }

            if (portions <= 0)
            {
                Log(clientId, "FAIL (нет порций)");
                return Error("Нет доступных порций");
            }

            Log(clientId, $"видит {portions} порций (БЕЗ LOCK)");

            Thread.Sleep(1000);

            using (var cmd = new SqlCommand(
                "UPDATE Dishes SET AvailablePortions = AvailablePortions - 1 WHERE Id=@d", conn))
            {
                cmd.Parameters.AddWithValue("@d", dishId);
                cmd.ExecuteNonQuery();
            }

            using var chk = new SqlCommand(
                "SELECT AvailablePortions FROM Dishes WHERE Id=@d", conn);
            chk.Parameters.AddWithValue("@d", dishId);
            int remaining = (int)chk.ExecuteScalar();

            if (node == Db.Primary)
                Replicator.ReplicatePortions(dishId, remaining);

            Log(clientId, $"SUCCESS (осталось {remaining})");

            return Success($"[{node.Name}] Client {clientId}: порция забронирована!", new
            {
                Dish = dishName,
                Remaining = remaining,
                ClientId = clientId,
                Node = node.Name
            });
        }

        public static string CreateOrder(JsonElement root, DbNode node)
        {
            var data = root.GetProperty("data");

            int customerId = data.GetProperty("CustomerId").GetInt32();
            int restaurantId = data.GetProperty("RestaurantId").GetInt32();
            var dishIds = data.GetProperty("DishIds")
                              .EnumerateArray()
                              .Select(x => x.GetInt32())
                              .ToArray();

            using var conn = node.Open();

            using (var cmd = new SqlCommand("SELECT COUNT(*) FROM Customers WHERE Id=@id", conn))
            {
                cmd.Parameters.AddWithValue("@id", customerId);
                if ((int)cmd.ExecuteScalar() == 0)
                    return Error("Клиент не найден");
            }

            using (var cmd = new SqlCommand("SELECT COUNT(*) FROM Restaurants WHERE Id=@id", conn))
            {
                cmd.Parameters.AddWithValue("@id", restaurantId);
                if ((int)cmd.ExecuteScalar() == 0)
                    return Error("Ресторан не найден");
            }

            decimal total = 0;
            foreach (var dishId in dishIds)
            {
                using var cmd = new SqlCommand(
                    "SELECT Price FROM Dishes WHERE Id=@id AND RestaurantId=@rid", conn);
                cmd.Parameters.AddWithValue("@id", dishId);
                cmd.Parameters.AddWithValue("@rid", restaurantId);
                var priceObj = cmd.ExecuteScalar();
                if (priceObj == null)
                    return Error($"Блюдо с ID {dishId} не найдено в меню ресторана");
                total += (decimal)priceObj;
            }

            using var tx = conn.BeginTransaction();
            try
            {
                int orderId;
                using (var cmd = new SqlCommand(@"
                    INSERT INTO Orders (CustomerId, RestaurantId, TotalAmount, Status, CreatedAt)
                    VALUES (@c, @r, @t, 'Pending', SYSDATETIME());
                    SELECT CAST(SCOPE_IDENTITY() AS INT);", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@c", customerId);
                    cmd.Parameters.AddWithValue("@r", restaurantId);
                    cmd.Parameters.AddWithValue("@t", total);
                    orderId = (int)cmd.ExecuteScalar();
                }

                foreach (var dishId in dishIds)
                {
                    using var cmd = new SqlCommand(
                        "INSERT INTO OrderDishes (OrderId, DishId) VALUES (@o, @d)", conn, tx);
                    cmd.Parameters.AddWithValue("@o", orderId);
                    cmd.Parameters.AddWithValue("@d", dishId);
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();

                var order = LoadOrder(conn, orderId);
                EventLog.OrderCreated(orderId, total);

                _ = PubSubHost.PublishAsync(new Event
                {
                    EventType = "OrderCreated",
                    EntityId = orderId,
                    Data = new Dictionary<string, object>
                    {
                        ["CustomerId"] = customerId,
                        ["RestaurantId"] = restaurantId,
                        ["TotalAmount"] = total
                    }
                });

                return Success($"Заказ создан на {node.Name}!", order);
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        public static string AddDish(JsonElement root, DbNode node)
        {
            var data = root.GetProperty("data");
            int orderId = data.GetProperty("OrderId").GetInt32();
            int dishId = data.GetProperty("DishId").GetInt32();

            using var conn = node.Open();

            int restaurantId;
            string status;
            using (var cmd = new SqlCommand(
                "SELECT RestaurantId, Status FROM Orders WHERE Id=@id", conn))
            {
                cmd.Parameters.AddWithValue("@id", orderId);
                using var r = cmd.ExecuteReader();
                if (!r.Read()) return Error("Заказ не найден");
                restaurantId = r.GetInt32(0);
                status = r.GetString(1);
            }

            if (status == "Cancelled") return Error("Заказ отменен");

            using (var cmd = new SqlCommand(
                "SELECT COUNT(*) FROM Dishes WHERE Id=@d AND RestaurantId=@r", conn))
            {
                cmd.Parameters.AddWithValue("@d", dishId);
                cmd.Parameters.AddWithValue("@r", restaurantId);
                if ((int)cmd.ExecuteScalar() == 0)
                    return Error("Блюдо не найдено в меню");
            }

            using var tx = conn.BeginTransaction();
            try
            {
                using (var cmd = new SqlCommand(
                    "INSERT INTO OrderDishes (OrderId, DishId) VALUES (@o, @d)", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@o", orderId);
                    cmd.Parameters.AddWithValue("@d", dishId);
                    cmd.ExecuteNonQuery();
                }

                using (var cmd = new SqlCommand(@"
                    UPDATE Orders
                    SET TotalAmount = (
                        SELECT ISNULL(SUM(d.Price), 0)
                        FROM OrderDishes od
                        JOIN Dishes d ON d.Id = od.DishId
                        WHERE od.OrderId = @o
                    )
                    WHERE Id = @o", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@o", orderId);
                    cmd.ExecuteNonQuery();
                }

                using (var cmd = new SqlCommand(
                    "UPDATE Dishes SET AvailablePortions = AvailablePortions - 1 WHERE Id=@d AND AvailablePortions > 0",
                    conn, tx))
                {
                    cmd.Parameters.AddWithValue("@d", dishId);
                    if (cmd.ExecuteNonQuery() == 0)
                        throw new Exception($"Порция блюда {dishId} недоступна");
                }

                tx.Commit();

                using var chk = new SqlCommand(
                    "SELECT AvailablePortions FROM Dishes WHERE Id=@d", conn);
                chk.Parameters.AddWithValue("@d", dishId);
                int remaining = (int)chk.ExecuteScalar();

                if (node == Db.Primary)
                    Replicator.ReplicatePortions(dishId, remaining);

                return Success("Блюдо добавлено!", LoadOrder(conn, orderId));
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        public static string ConfirmOrder(JsonElement root, DbNode node)
        {
            var data = root.GetProperty("data");
            int orderId = data.GetProperty("OrderId").GetInt32();

            using var conn = node.Open();

            string status;
            using (var cmd = new SqlCommand("SELECT Status FROM Orders WHERE Id=@id", conn))
            {
                cmd.Parameters.AddWithValue("@id", orderId);
                var s = cmd.ExecuteScalar();
                if (s == null) return Error("Заказ не найден");
                status = (string)s;
            }

            if (status != "Pending")
                return Error($"Нельзя подтвердить заказ в статусе {status}");

            using (var cmd = new SqlCommand(@"
                UPDATE Orders
                SET Status='Confirmed', ConfirmedAt=SYSDATETIME()
                WHERE Id=@id", conn))
            {
                cmd.Parameters.AddWithValue("@id", orderId);
                cmd.ExecuteNonQuery();
            }

            EventLog.OrderConfirmed(orderId);
            return Success("Заказ подтверждён!", LoadOrder(conn, orderId));
        }

        public static string CancelOrder(JsonElement root, DbNode node)
        {
            var data = root.GetProperty("data");
            int orderId = data.GetProperty("OrderId").GetInt32();

            using var conn = node.Open();

            string status;
            using (var cmd = new SqlCommand("SELECT Status FROM Orders WHERE Id=@id", conn))
            {
                cmd.Parameters.AddWithValue("@id", orderId);
                var s = cmd.ExecuteScalar();
                if (s == null) return Error("Заказ не найден");
                status = (string)s;
            }

            if (status == "Delivered") return Error("Заказ уже доставлен");
            if (status == "Cancelled") return Error("Заказ уже отменён");

            using var tx = conn.BeginTransaction();
            try
            {
                using (var cmd = new SqlCommand(@"
                    UPDATE Orders
                    SET Status='Cancelled', CancelledAt=SYSDATETIME()
                    WHERE Id=@id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@id", orderId);
                    cmd.ExecuteNonQuery();
                }

                using (var cmd = new SqlCommand(@"
                    UPDATE d
                    SET d.AvailablePortions = d.AvailablePortions + 1
                    FROM Dishes d
                    JOIN OrderDishes od ON od.DishId = d.Id
                    WHERE od.OrderId = @o", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@o", orderId);
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();

                if (node == Db.Primary)
                {
                    using var listCmd = new SqlCommand(@"
                        SELECT DISTINCT d.Id, d.AvailablePortions
                        FROM Dishes d
                        JOIN OrderDishes od ON od.DishId = d.Id
                        WHERE od.OrderId = @o", conn);
                    listCmd.Parameters.AddWithValue("@o", orderId);
                    using var r = listCmd.ExecuteReader();
                    while (r.Read())
                    {
                        int dId = r.GetInt32(0);
                        int portions = r.GetInt32(1);
                        Replicator.ReplicatePortions(dId, portions);
                    }
                }

                EventLog.OrderCancelled(orderId);

                _ = PubSubHost.PublishAsync(new Event
                {
                    EventType = "OrderCancelled",
                    EntityId = orderId,
                    Data = new Dictionary<string, object>
                    {
                        ["Reason"] = "User requested"
                    }
                });

                return Success("Заказ отменен!", LoadOrder(conn, orderId));
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        public static string AssignDelivery(JsonElement root, DbNode node)
        {
            var data = root.GetProperty("data");
            int orderId = data.GetProperty("OrderId").GetInt32();
            string deliveryPerson = data.GetProperty("DeliveryPerson").GetString();

            using var conn = node.Open();

            string status;
            using (var cmd = new SqlCommand("SELECT Status FROM Orders WHERE Id=@id", conn))
            {
                cmd.Parameters.AddWithValue("@id", orderId);
                var s = cmd.ExecuteScalar();
                if (s == null) return Error("Заказ не найден");
                status = (string)s;
            }

            if (status == "Cancelled") return Error("Заказ отменен");
            if (status == "Delivered") return Error("Заказ уже доставлен");

            using var tx = conn.BeginTransaction();
            try
            {
                int deliveryId;
                using (var cmd = new SqlCommand(@"
                    INSERT INTO Deliveries (OrderId, DeliveryPerson, Status, AssignedAt)
                    VALUES (@o, @p, 'Assigned', SYSDATETIME());
                    SELECT CAST(SCOPE_IDENTITY() AS INT);", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@o", orderId);
                    cmd.Parameters.AddWithValue("@p", deliveryPerson);
                    deliveryId = (int)cmd.ExecuteScalar();
                }

                using (var cmd = new SqlCommand(
                    "UPDATE Orders SET Status='Delivering' WHERE Id=@id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@id", orderId);
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();

                EventLog.DeliveryAssigned(orderId, deliveryPerson);

                _ = PubSubHost.PublishAsync(new Event
                {
                    EventType = "DeliveryAssigned",
                    EntityId = orderId,
                    Data = new Dictionary<string, object>
                    {
                        ["Courier"] = deliveryPerson
                    }
                });

                var delivery = LoadDelivery(conn, deliveryId);
                return Success($"Курьер {deliveryPerson} назначен!", delivery);
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        public static string DeliverOrder(JsonElement root, DbNode node)
        {
            var data = root.GetProperty("data");
            int orderId = data.GetProperty("OrderId").GetInt32();

            using var conn = node.Open();

            string status;
            using (var cmd = new SqlCommand("SELECT Status FROM Orders WHERE Id=@id", conn))
            {
                cmd.Parameters.AddWithValue("@id", orderId);
                var s = cmd.ExecuteScalar();
                if (s == null) return Error("Заказ не найден");
                status = (string)s;
            }

            if (status == "Cancelled") return Error("Заказ отменён");
            if (status == "Delivered") return Error("Заказ уже доставлен");
            if (status != "Delivering")
                return Error($"Нельзя подтвердить доставку заказа в статусе {status}");

            string deliveryPerson;
            using (var cmd = new SqlCommand(
                "SELECT TOP 1 DeliveryPerson FROM Deliveries WHERE OrderId=@o ORDER BY Id DESC", conn))
            {
                cmd.Parameters.AddWithValue("@o", orderId);
                var p = cmd.ExecuteScalar();
                if (p == null) return Error("Доставка не найдена");
                deliveryPerson = (string)p;
            }

            using var tx = conn.BeginTransaction();
            try
            {
                using (var cmd = new SqlCommand(
                    "UPDATE Orders SET Status='Delivered' WHERE Id=@id", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@id", orderId);
                    cmd.ExecuteNonQuery();
                }

                using (var cmd = new SqlCommand(@"
                    UPDATE Deliveries
                    SET Status='Delivered'
                    WHERE OrderId=@o", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@o", orderId);
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();

                EventLog.OrderDelivered(orderId, deliveryPerson);
                return Success("Заказ доставлен!", LoadOrder(conn, orderId));
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        public static string GetOrder(JsonElement root, DbNode node)
        {
            var data = root.GetProperty("data");
            int orderId = data.GetProperty("OrderId").GetInt32();

            using var conn = node.Open();
            var order = LoadOrder(conn, orderId);
            if (order == null) return Error("Заказ не найден");
            return Success($"Заказ найден ({node.Name})", order);
        }

        public static string GetAllOrders(DbNode node)
        {
            using var conn = node.Open();

            var ids = new List<int>();
            using (var cmd = new SqlCommand("SELECT Id FROM Orders ORDER BY Id", conn))
            using (var r = cmd.ExecuteReader())
            {
                while (r.Read()) ids.Add(r.GetInt32(0));
            }

            var orders = ids.Select(id => LoadOrder(conn, id)).Where(o => o != null).ToList();
            return Success($"OK ({node.Name})", orders);
        }

        public static string GetAllEvents()
        {
            return Success("OK", EventLog.GetAll());
        }

        private static object LoadOrder(SqlConnection conn, int orderId)
        {
            using var cmd = new SqlCommand(@"
                SELECT Id, CustomerId, RestaurantId, TotalAmount, Status,
                       CreatedAt, ConfirmedAt, CancelledAt
                FROM Orders WHERE Id=@id", conn);
            cmd.Parameters.AddWithValue("@id", orderId);

            int id, customerId, restaurantId;
            decimal totalAmount;
            string status;
            DateTime createdAt;
            DateTime? confirmedAt, cancelledAt;

            using (var r = cmd.ExecuteReader())
            {
                if (!r.Read()) return null;
                id = r.GetInt32(0);
                customerId = r.GetInt32(1);
                restaurantId = r.GetInt32(2);
                totalAmount = r.GetDecimal(3);
                status = r.GetString(4);
                createdAt = r.GetDateTime(5);
                confirmedAt = r.IsDBNull(6) ? (DateTime?)null : r.GetDateTime(6);
                cancelledAt = r.IsDBNull(7) ? (DateTime?)null : r.GetDateTime(7);
            }

            var dishes = new List<object>();
            using (var cmd2 = new SqlCommand(@"
                SELECT d.Id, d.Name, d.Price, d.Description, d.AvailablePortions
                FROM OrderDishes od
                JOIN Dishes d ON d.Id = od.DishId
                WHERE od.OrderId = @id", conn))
            {
                cmd2.Parameters.AddWithValue("@id", orderId);
                using var r2 = cmd2.ExecuteReader();
                while (r2.Read())
                {
                    dishes.Add(new
                    {
                        Id = r2.GetInt32(0),
                        Name = r2.GetString(1),
                        Price = r2.GetDecimal(2),
                        Description = r2.IsDBNull(3) ? null : r2.GetString(3),
                        AvailablePortions = r2.GetInt32(4)
                    });
                }
            }

            return new
            {
                Id = id,
                CustomerId = customerId,
                RestaurantId = restaurantId,
                Dishes = dishes,
                TotalAmount = totalAmount,
                Status = status,
                CreatedAt = createdAt,
                ConfirmedAt = confirmedAt,
                CancelledAt = cancelledAt
            };
        }

        private static object LoadDelivery(SqlConnection conn, int deliveryId)
        {
            using var cmd = new SqlCommand(@"
                SELECT Id, OrderId, DeliveryPerson, Status, AssignedAt
                FROM Deliveries WHERE Id=@id", conn);
            cmd.Parameters.AddWithValue("@id", deliveryId);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            return new
            {
                Id = r.GetInt32(0),
                OrderId = r.GetInt32(1),
                DeliveryPerson = r.GetString(2),
                Status = r.GetString(3),
                AssignedAt = r.GetDateTime(4)
            };
        }

        public static string GetDish(JsonElement root, DbNode node)
        {
            var data = root.GetProperty("data");
            int restaurantId = data.GetProperty("RestaurantId").GetInt32();
            int dishId = data.GetProperty("DishId").GetInt32();

            using var conn = node.Open();
            using var cmd = new SqlCommand(@"
        SELECT Name, Price, Description, AvailablePortions
        FROM Dishes
        WHERE Id=@d AND RestaurantId=@r", conn);
            cmd.Parameters.AddWithValue("@d", dishId);
            cmd.Parameters.AddWithValue("@r", restaurantId);

            using var reader = cmd.ExecuteReader();
            if (!reader.Read())
                return Error("Блюдо не найдено");

            return Success($"OK ({node.Name})", new
            {
                Id = dishId,
                Name = reader.GetString(0),
                Price = reader.GetDecimal(1),
                Description = reader.IsDBNull(2) ? null : reader.GetString(2),
                AvailablePortions = reader.GetInt32(3)
            });
        }

        private static void Log(int clientId, string message)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Client {clientId} -> {message}");
        }

        private static string Success(string message, object data)
        {
            return JsonSerializer.Serialize(new
            {
                success = true,
                message,
                data
            });
        }

        private static string Error(string message)
        {
            return JsonSerializer.Serialize(new
            {
                success = false,
                message
            });
        }
    }
}