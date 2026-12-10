using System;
using System.Text.Json;
using DistributedSystem.Server.Cluster;
using DistributedSystem.Server.PubSub;

namespace DistributedSystem.Server
{
    public static class RequestHandler
    {
        private static bool IsWriteOperation(string op) => op switch
        {
            "create" => true,
            "add" => true,
            "cancel" => true,
            "confirm" => true,
            "delivery" => true,
            "deliver" => true,
            "book" => true,
            "bookUnsafe" => true,
            _ => false
        };

        public static string Process(string requestJson, int clientId = 0)
        {
            try
            {
                using var doc = JsonDocument.Parse(requestJson);
                var root = doc.RootElement;

                if (!root.TryGetProperty("operation", out var op))
                    return Error("Не указана операция");

                string operation = op.GetString();

                switch (operation)
                {
                    case "nodeState": return NodeStatus();
                    case "simulateFailure": return SimulateFailure(root);
                    case "restore": return RestorePrimary();
                    case "sync": return Sync();
                    case "compare": return Compare();
                    case "events": return BusinessLogic.GetAllEvents();
                    case "time": return BusinessLogic.GetServerTime(root);
                    case "subscribers": return GetSubscribersInfo();
                    case "setSubscriberState": return SetSubscriberState(root);
                    case "flushRetries": return FlushRetries();
                    case "analytics": return AnalyticsStats();
                    case "publishEvent": return PublishEvent(root);
                    case "clusterState": return ClusterState();
                    case "electLeader": return ElectLeader();
                    case "failNode": return FailNode(root);
                    case "restoreNode": return RestoreNode(root);
                    case "heartbeat": return Heartbeat();
                    case "propose": return Propose(root);
                }

                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Request received: {operation}");

                var primaryState = Db.Primary.CheckState();
                var replicaState = Db.Replica.CheckState();
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Primary -> CHECK -> {primaryState}");
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Replica -> CHECK -> {replicaState}");

                if (primaryState != NodeState.AVAILABLE && replicaState != NodeState.AVAILABLE)
                {
                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Request -> FAIL (оба экземпляра недоступны)");
                    return Error("Оба экземпляра данных недоступны. Попробуйте позже.");
                }

                DbNode node;
                if (primaryState == NodeState.AVAILABLE)
                {
                    node = Db.Primary;
                }
                else
                {
                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Failover -> START");
                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Request redirected to Replica");
                    EventLog.Failover("Primary", "Replica");
                    node = Db.Replica;
                }

                if (IsWriteOperation(operation)
                    && primaryState == NodeState.AVAILABLE
                    && replicaState == NodeState.AVAILABLE)
                {
                    bool consistent = Replicator.SamePortions(out _);
                    if (!consistent)
                    {
                        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] WRITE BLOCKED: Primary != Replica");
                        return Error("Выполните синхронизацию Primary <- Replica (п.17).");
                    }
                }

                string result = operation switch
                {
                    "create" => BusinessLogic.CreateOrder(root, node),
                    "add" => BusinessLogic.AddDish(root, node),
                    "cancel" => BusinessLogic.CancelOrder(root, node),
                    "confirm" => BusinessLogic.ConfirmOrder(root, node),
                    "delivery" => BusinessLogic.AssignDelivery(root, node),
                    "deliver" => BusinessLogic.DeliverOrder(root, node),
                    "get" => BusinessLogic.GetOrder(root, node),
                    "list" => BusinessLogic.GetAllOrders(node),
                    "book" => BusinessLogic.BookDish(root, clientId, node),
                    "bookUnsafe" => BusinessLogic.BookDishUnsafe(root, clientId, node),
                    "getDish" => BusinessLogic.GetDish(root, node),
                    _ => Error($"Неизвестная операция: {operation}")
                };

                bool ok = result.Contains("\"success\":true");
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Request -> {(ok ? "SUCCESS" : "FAIL")}");
                return result;
            }
            catch (JsonException)
            {
                return Error("Неверный формат JSON");
            }
            catch (Exception ex)
            {
                return Error($"Ошибка: {ex.Message}");
            }
        }

        private static string NodeStatus()
        {
            var ps = Db.Primary.CheckState();
            var rs = Db.Replica.CheckState();

            bool both = ps == NodeState.AVAILABLE && rs == NodeState.AVAILABLE;
            bool consistent = both && Replicator.SamePortions(out _);

            bool writeAllowed = !both || consistent;

            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] NODE STATE: Primary={ps}, Replica={rs}, Consistent={consistent}");

            return JsonSerializer.Serialize(new
            {
                success = true,
                message = writeAllowed
                    ? (both ? "Оба экземпляра доступны и синхронизированы — запись разрешена"
                            : "Один экземпляр недоступен — работа через доступный, запись разрешена")
                    : "Оба экземпляра доступны, но данные рассинхронизированы — запись заблокирована",
                data = new
                {
                    Primary = ps.ToString(),
                    Replica = rs.ToString(),
                    Consistent = consistent,
                    WriteAllowed = writeAllowed,
                    SourceOfTruth = "Replica"
                }
            });
        }

        private static string SimulateFailure(JsonElement root)
        {
            var data = root.GetProperty("data");
            string node = data.GetProperty("Node").GetString();
            bool on = data.GetProperty("On").GetBoolean();

            if (node == "Primary" || node == "Both") Db.Primary.SimulatedFailure = on;
            if (node == "Replica" || node == "Both") Db.Replica.SimulatedFailure = on;

            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] SIMULATE FAILURE {node} -> {(on ? "UNAVAILABLE" : "AVAILABLE")}");
            return NodeStatus();
        }

        private static string RestorePrimary()
        {
            Db.Primary.SimulatedFailure = false;
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Primary -> RECOVERY -> AVAILABLE");
            EventLog.Recovery("Primary");
            return NodeStatus();
        }

        private static string Sync()
        {
            if (Db.Primary.CheckState() != NodeState.AVAILABLE ||
                Db.Replica.CheckState() != NodeState.AVAILABLE)
            {
                return Error("Синхронизация невозможна: один из экземпляров недоступен.");
            }

            bool ok = Replicator.FullSync();
            bool same = Replicator.SamePortions(out string report);

            EventLog.Synchronization(ok && same);

            return JsonSerializer.Serialize(new
            {
                success = ok && same,
                message = ok && same
                    ? "Синхронизация Primary <- Replica выполнена. Данные согласованы, запись разрешена."
                    : "Синхронизация не удалась или данные всё ещё различаются",
                data = new { report }
            });
        }

        private static string Compare()
        {
            bool same = Replicator.SamePortions(out string report);
            return JsonSerializer.Serialize(new
            {
                success = true,
                message = same
                    ? "Primary = Replica (согласовано). Запись разрешена."
                    : "Расхождение обнаружено. Запись запрещена до синхронизации Primary <- Replica.",
                data = new { consistent = same, report }
            });
        }

        private static string GetSubscribersInfo()
        {
            var broker1 = PubSubHost.Broker1.GetSubscribersWithState()
                .Select(s => new { Name = s.Name, State = s.IsAvailable ? "AVAILABLE" : "UNAVAILABLE" })
                .ToList();

            var broker2 = PubSubHost.Broker2.GetSubscribersWithState()
                .Select(s => new { Name = s.Name, State = s.IsAvailable ? "AVAILABLE" : "UNAVAILABLE" })
                .ToList();

            var data = new
            {
                Broker1 = broker1,
                Broker2 = broker2,
                RetryQueue1 = PubSubHost.Broker1.RetryQueueSize,
                RetryQueue2 = PubSubHost.Broker2.RetryQueueSize
            };

            return JsonSerializer.Serialize(new { success = true, message = "Подписчики и очереди", data });
        }

        private static string SetSubscriberState(JsonElement root)
        {
            var data = root.GetProperty("data");
            string name = data.GetProperty("Name").GetString();
            bool on = data.GetProperty("Available").GetBoolean();

            PubSubHost.SetSubscriberState(name, on);

            return JsonSerializer.Serialize(new
            {
                success = true,
                message = $"Подписчик {name} -> {(on ? "AVAILABLE" : "UNAVAILABLE")}",
                data = new { Name = name, Available = on }
            });
        }

        private static string FlushRetries()
        {
            int n = PubSubHost.FlushRetriesAsync().GetAwaiter().GetResult();
            return JsonSerializer.Serialize(new
            {
                success = true,
                message = $"Повторно доставлено: {n}",
                data = new { Redelivered = n }
            });
        }

        private static string AnalyticsStats()
        {
            string report = PubSubHost.Analytics.GetReport();
            return JsonSerializer.Serialize(new
            {
                success = true,
                message = "Статистика Analytics",
                data = new { Report = report, Counters = PubSubHost.Analytics.Counters }
            });
        }

        private static string PublishEvent(JsonElement root)
        {
            var data = root.GetProperty("data");
            string type = data.GetProperty("EventType").GetString();
            int entityId = data.TryGetProperty("EntityId", out var e) ? e.GetInt32() : 0;

            var evt = new DistributedSystem.Server.PubSub.Event
            {
                EventType = type,
                EntityId = entityId
            };

            bool ok = PubSubHost.PublishAsync(evt).GetAwaiter().GetResult();
            return JsonSerializer.Serialize(new
            {
                success = ok,
                message = ok ? $"Опубликовано: {type} #{entityId}" : "Ошибка публикации",
                data = new { EventType = type, EntityId = entityId }
            });
        }
        private static string ClusterState()
        {
            return JsonSerializer.Serialize(new
            {
                success = true,
                message = "Состояние кластера",
                data = ClusterHost.Cluster.Snapshot()
            });
        }

        private static string ElectLeader()
        {
            var leader = ClusterHost.Cluster.ElectLeader();
            return JsonSerializer.Serialize(new
            {
                success = leader != null,
                message = leader != null ? $"{leader.Name} elected as LEADER" : "Election failed",
                data = ClusterHost.Cluster.Snapshot()
            });
        }

        private static string FailNode(JsonElement root)
        {
            var data = root.GetProperty("data");
            int id = data.GetProperty("Id").GetInt32();
            ClusterHost.Cluster.FailNode(id);
            return JsonSerializer.Serialize(new
            {
                success = true,
                message = $"Node {id} -> FAILED",
                data = ClusterHost.Cluster.Snapshot()
            });
        }

        private static string RestoreNode(JsonElement root)
        {
            var data = root.GetProperty("data");
            int id = data.GetProperty("Id").GetInt32();
            ClusterHost.Cluster.RestoreNode(id);
            return JsonSerializer.Serialize(new
            {
                success = true,
                message = $"Node {id} -> AVAILABLE",
                data = ClusterHost.Cluster.Snapshot()
            });
        }

        private static string Heartbeat()
        {
            var leader = ClusterHost.Cluster.CheckAndReelectIfNeeded();
            return JsonSerializer.Serialize(new
            {
                success = leader != null,
                message = leader != null ? $"{leader.Name} is LEADER" : "No leader",
                data = ClusterHost.Cluster.Snapshot()
            });
        }

        private static string Propose(JsonElement root)
        {
            var data = root.GetProperty("data");
            string value = data.GetProperty("Value").GetString();

            bool voteYes = true;
            if (data.TryGetProperty("VoteYes", out var v)) voteYes = v.GetBoolean();

            var r = ClusterHost.Cluster.Propose(value, voteYes);

            return JsonSerializer.Serialize(new
            {
                success = r.Achieved,
                message = r.Achieved ? $"CONSENSUS ACHIEVED ({value})" : "CONSENSUS NOT ACHIEVED",
                data = new
                {
                    r.Value,
                    r.Yes,
                    r.No,
                    r.NoResponse,
                    r.Majority,
                    r.Achieved,
                    Leader = ClusterHost.Cluster.Leader?.Id
                }
            });
        }
        private static string Error(string message)
            => JsonSerializer.Serialize(new { success = false, message });
    }
}