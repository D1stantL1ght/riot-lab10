using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Microsoft.Data.SqlClient;
using DistributedSystem.Client;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using DistributedSystem.Server.PubSub;
using DistributedSystem.Server.Cluster;
using Event = DistributedSystem.Server.PubSub.Event;
using NUnit.Framework.Legacy;

namespace tests
{
    public class TestRecordingSubscriber : SubscriberBase
    {
        public override string Name { get; }
        public override IReadOnlyCollection<string> SubscribedTypes { get; }

        public ConcurrentQueue<Event> Received { get; } = new();
        public int HandleCalls;

        public TestRecordingSubscriber(string name, params string[] types) : base(0)
        {
            Name = name;
            SubscribedTypes = types;
        }

        protected override Task OnHandleAsync(Event evt)
        {
            Interlocked.Increment(ref HandleCalls);
            Received.Enqueue(evt);
            return Task.CompletedTask;
        }
    }

    [TestFixture]
    [NonParallelizable]
    public class ClientTests
    {
        private RequestBuilder _builder;

        private static readonly string ConnectionString =
     Environment.GetEnvironmentVariable("ConnectionStrings__Primary")
     ?? "Server=localhost;Database=RIOT;Integrated Security=True;TrustServerCertificate=True;";

        private static readonly string ReplicaConnectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__Replica")
            ?? "Server=localhost;Database=RIOT_REPLICA;Integrated Security=True;TrustServerCertificate=True;";

        [SetUp]
        public void Setup()
        {
            _builder = new RequestBuilder();
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                var c = new Client();
                if (c.Connect())
                {
                    c.Send(_builder.SimulateFailure("Primary", false));
                    c.Send(_builder.SimulateFailure("Replica", false));
                    c.Send(_builder.Sync());
                    c.Disconnect();
                }
            }
            catch { }
        }

        private static void ResetDatabase()
        {
            using var conn = new SqlConnection(ConnectionString);
            conn.Open();

            using (var cmd = new SqlCommand(@"
                DELETE FROM OrderDishes;
                DELETE FROM Deliveries;
                DELETE FROM Orders;", conn))
                cmd.ExecuteNonQuery();

            using (var cmd = new SqlCommand(
                "UPDATE Dishes SET AvailablePortions = 5 WHERE Id IN (1,2,3);" +
                "UPDATE Dishes SET AvailablePortions = 1 WHERE Id IN (4,5,6);", conn))
                cmd.ExecuteNonQuery();
        }

        private static void ResetDatabaseOn(string connStr)
        {
            using var conn = new SqlConnection(connStr);
            conn.Open();

            using (var cmd = new SqlCommand(@"
                DELETE FROM OrderDishes;
                DELETE FROM Deliveries;
                DELETE FROM Orders;", conn))
                cmd.ExecuteNonQuery();

            using (var cmd = new SqlCommand(
                "UPDATE Dishes SET AvailablePortions = 5 WHERE Id IN (1,2,3);" +
                "UPDATE Dishes SET AvailablePortions = 1 WHERE Id IN (4,5,6);", conn))
                cmd.ExecuteNonQuery();
        }

        private static void ResetBothDatabases()
        {
            ResetDatabase();
            ResetDatabaseOn(ReplicaConnectionString);
        }

        private static int GetPortions(int dishId)
        {
            using var conn = new SqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new SqlCommand("SELECT AvailablePortions FROM Dishes WHERE Id=@id", conn);
            cmd.Parameters.AddWithValue("@id", dishId);
            return (int)cmd.ExecuteScalar();
        }

        private static int GetPortionsFrom(string connStr, int dishId)
        {
            using var conn = new SqlConnection(connStr);
            conn.Open();
            using var cmd = new SqlCommand("SELECT AvailablePortions FROM Dishes WHERE Id=@id", conn);
            cmd.Parameters.AddWithValue("@id", dishId);
            return (int)cmd.ExecuteScalar();
        }

        private static int GetOrdersCount()
        {
            using var conn = new SqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new SqlCommand("SELECT COUNT(*) FROM Orders", conn);
            return (int)cmd.ExecuteScalar();
        }

        private static bool IsSuccess(string response)
        {
            using var doc = JsonDocument.Parse(response);
            return doc.RootElement.TryGetProperty("success", out var s) && s.GetBoolean();
        }

        private static string? GetMessage(string response)
        {
            using var doc = JsonDocument.Parse(response);
            return doc.RootElement.TryGetProperty("message", out var m) ? m.GetString() : null;
        }

        private static string? GetStringProp(JsonElement el, string prop)
        {
            return el.TryGetProperty(prop, out var p) ? p.GetString() : null;
        }

        private Client MakeClient()
        {
            string host = Environment.GetEnvironmentVariable("SERVER_HOST") ?? "127.0.0.1";
            int port = int.TryParse(Environment.GetEnvironmentVariable("SERVER_PORT"), out var p) ? p : 8888;

            var c = new Client(host, port);
            Assert.That(c.Connect(), Is.True, "Сервер недоступен");
            return c;
        }

        [Test]
        public void Test1_BookDish_OnePortion_Success()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                Assert.That(GetPortions(4), Is.EqualTo(1), "Подготовка: 1 порция у блюда 4");

                string response = client.Send(_builder.BookDish(2, 4));
                Assert.That(IsSuccess(response), Is.True, $"Ожидался SUCCESS: {response}");

                Assert.That(GetPortions(4), Is.EqualTo(0), "Порция должна быть списана (1 -> 0)");
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test2_BookDish_TwoClients_OnePortion_OnlyOneSucceeds()
        {
            ResetBothDatabases();
            var client1 = MakeClient();
            var client2 = MakeClient();
            try
            {
                Assert.That(GetPortions(4), Is.EqualTo(1), "Подготовка: 1 порция");

                var t1 = Task.Run(() => client1.Send(_builder.BookDish(2, 4)));
                Thread.Sleep(200);
                var t2 = Task.Run(() => client2.Send(_builder.BookDish(2, 4)));

                Task.WaitAll(t1, t2);

                bool ok1 = IsSuccess(t1.Result);
                bool ok2 = IsSuccess(t2.Result);

                Console.WriteLine($"Client 1: success={ok1}, msg={GetMessage(t1.Result)}");
                Console.WriteLine($"Client 2: success={ok2}, msg={GetMessage(t2.Result)}");

                Assert.That(ok1 ^ ok2, Is.True,
                    "Ровно один клиент должен получить SUCCESS, второй — FAIL (lock не работает)");

                Assert.That(GetPortions(4), Is.EqualTo(0),
                    "Остаток должен быть 0, а не отрицательным");
            }
            finally
            {
                client1.Disconnect();
                client2.Disconnect();
            }
        }

        [Test]
        public void Test3_BookDish_NoPortions_ReturnsFail()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                string first = client.Send(_builder.BookDish(2, 4));
                Assert.That(IsSuccess(first), Is.True, "Первый запрос — SUCCESS");

                string second = client.Send(_builder.BookDish(2, 4));
                Assert.That(IsSuccess(second), Is.False, "Второй запрос — FAIL");

                Assert.That(GetPortions(4), Is.EqualTo(0), "Остаток = 0");
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test4_BookDish_Success_CommitPersists()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                int before = GetPortions(1);
                Assert.That(before, Is.EqualTo(5), "Подготовка: 5 порций у блюда 1");

                string response = client.Send(_builder.BookDish(1, 1));
                Assert.That(IsSuccess(response), Is.True, $"Ожидался SUCCESS: {response}");

                Assert.That(GetPortions(1), Is.EqualTo(before - 1),
                    "После COMMIT порция должна быть списана: 5 -> 4");
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test5_BookDish_NoPortions_RollbackKeepsDbIntact()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                string take = client.Send(_builder.BookDish(2, 4));
                Assert.That(IsSuccess(take), Is.True, "Подготовка: первая бронь успешна");
                Assert.That(GetPortions(4), Is.EqualTo(0), "Подготовка: 0 порций");

                string response = client.Send(_builder.BookDish(2, 4));
                Assert.That(IsSuccess(response), Is.False,
                    $"Ожидался FAIL (нет порций), ответ: {response}");

                Assert.That(GetPortions(4), Is.EqualTo(0),
                    "После ROLLBACK порции не должны измениться (остаётся 0)");
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test6_UnknownOperation_ReturnsFail()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                string response = client.Send("{\"operation\":\"nonexistent\",\"data\":{}}");
                Assert.That(IsSuccess(response), Is.False, "Неизвестная операция -> FAIL");
                Assert.That(GetMessage(response), Does.Contain("Неизвестная").IgnoreCase);
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test7_InvalidJson_ReturnsFail()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                string response = client.Send("это не json");
                Assert.That(IsSuccess(response), Is.False, "Невалидный JSON -> FAIL");
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test8_BookDish_NonExistentDish_ReturnsFail()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                string response = client.Send(_builder.BookDish(2, 999));
                Assert.That(IsSuccess(response), Is.False, "Несуществующее блюдо -> FAIL");
                Assert.That(GetMessage(response), Does.Contain("не найдено").IgnoreCase);
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test9_GetOrder_NonExistent_ReturnsFail()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                string response = client.Send(_builder.GetOrder(99999));
                Assert.That(IsSuccess(response), Is.False, "Несуществующий заказ -> FAIL");
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test9b_BookDish_ErrorBetweenDml_NoIntermediateData()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                int ordersBefore = GetOrdersCount();
                int portionsBefore = GetPortions(1);
                Assert.That(portionsBefore, Is.EqualTo(5), "Подготовка: 5 порций у блюда 1");

                string request = "{\"operation\":\"book\",\"data\":{\"RestaurantId\":0,\"DishId\":1}}";
                string response = client.Send(request);

                Assert.That(IsSuccess(response), Is.False,
                    $"Ожидался FAIL: {response}");

                Assert.That(GetOrdersCount(), Is.EqualTo(ordersBefore),
                    "В Orders остался заказ-резерв (промежуточные данные) — атомарность нарушена");

                Assert.That(GetPortions(1), Is.EqualTo(portionsBefore),
                    "Порция блюда изменилась — DML #2 не должна была выполниться");
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test10_InitialState_PrimaryEqualsReplica()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                string response = client.Send(_builder.Compare());
                Assert.That(IsSuccess(response), Is.True, $"Ожидался SUCCESS: {response}");

                using (var doc = JsonDocument.Parse(response))
                {
                    bool consistent = doc.RootElement
                        .GetProperty("data")
                        .GetProperty("consistent")
                        .GetBoolean();
                    Assert.That(consistent, Is.True, "Начальное состояние: Primary = Replica");
                }

                Assert.That(GetPortionsFrom(ConnectionString, 4), Is.EqualTo(1));
                Assert.That(GetPortionsFrom(ReplicaConnectionString, 4), Is.EqualTo(1));
                Assert.That(GetPortionsFrom(ConnectionString, 1), Is.EqualTo(5));
                Assert.That(GetPortionsFrom(ReplicaConnectionString, 1), Is.EqualTo(5));
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test11_BookDish_ReplicatesToReplica()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                Assert.That(GetPortionsFrom(ConnectionString, 4), Is.EqualTo(1));
                Assert.That(GetPortionsFrom(ReplicaConnectionString, 4), Is.EqualTo(1));

                string response = client.Send(_builder.BookDish(2, 4));
                Assert.That(IsSuccess(response), Is.True, $"Ожидался SUCCESS: {response}");

                int primaryAfter = GetPortionsFrom(ConnectionString, 4);
                int replicaAfter = GetPortionsFrom(ReplicaConnectionString, 4);

                Assert.That(primaryAfter, Is.EqualTo(0), "Primary: 1 -> 0");
                Assert.That(replicaAfter, Is.EqualTo(0), "Replica: 1 -> 0 (репликация сработала)");
                Assert.That(primaryAfter, Is.EqualTo(replicaAfter), "Primary = Replica после репликации");
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test12_PrimaryFailure_IsDetected()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                string before = client.Send(_builder.GetNodeState());
                using (var doc = JsonDocument.Parse(before))
                {
                    var d = doc.RootElement.GetProperty("data");
                    Assert.That(GetStringProp(d, "Primary"), Is.EqualTo("AVAILABLE"));
                    Assert.That(GetStringProp(d, "Replica"), Is.EqualTo("AVAILABLE"));
                }

                client.Send(_builder.SimulateFailure("Primary", true));

                string after = client.Send(_builder.GetNodeState());
                using (var doc = JsonDocument.Parse(after))
                {
                    var d = doc.RootElement.GetProperty("data");
                    Assert.That(GetStringProp(d, "Primary"), Is.EqualTo("UNAVAILABLE"),
                        "Primary должен быть UNAVAILABLE");
                    Assert.That(GetStringProp(d, "Replica"), Is.EqualTo("AVAILABLE"),
                        "Replica должен остаться AVAILABLE");
                }
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test13_Failover_RequestServedByReplica()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                client.Send(_builder.SimulateFailure("Primary", true));

                string readResp = client.Send(_builder.GetDish(2, 5));
                Assert.That(IsSuccess(readResp), Is.True,
                    $"Чтение через Replica должно быть SUCCESS: {readResp}");
                Assert.That(GetMessage(readResp), Does.Contain("Replica").IgnoreCase,
                    "Ответ должен быть помечен как обслуженный Replica");

                string writeResp = client.Send(_builder.BookDish(2, 5));
                Assert.That(IsSuccess(writeResp), Is.True,
                    $"Запись через Replica должна быть SUCCESS: {writeResp}");

                Assert.That(GetPortionsFrom(ReplicaConnectionString, 5), Is.EqualTo(0),
                    "Replica: 1 -> 0");
                Assert.That(GetPortionsFrom(ConnectionString, 5), Is.EqualTo(1),
                    "Primary не тронут (работали через Replica)");
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test14_PrimaryRecovery_AvailableAgain()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                client.Send(_builder.SimulateFailure("Primary", true));
                client.Send(_builder.RestorePrimary());

                string response = client.Send(_builder.GetNodeState());
                using var doc = JsonDocument.Parse(response);
                var d = doc.RootElement.GetProperty("data");

                Assert.That(GetStringProp(d, "Primary"), Is.EqualTo("AVAILABLE"),
                    "После Recovery Primary должен быть AVAILABLE");
                Assert.That(GetStringProp(d, "Replica"), Is.EqualTo("AVAILABLE"));
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test15_Sync_RestoresConsistency()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                using (var conn = new SqlConnection(ReplicaConnectionString))
                {
                    conn.Open();
                    using var cmd = new SqlCommand(
                        "UPDATE Dishes SET AvailablePortions = 0 WHERE Id=4", conn);
                    cmd.ExecuteNonQuery();
                }

                Assert.That(GetPortionsFrom(ConnectionString, 4), Is.EqualTo(1));
                Assert.That(GetPortionsFrom(ReplicaConnectionString, 4), Is.EqualTo(0));

                string syncResp = client.Send(_builder.Sync());
                Assert.That(IsSuccess(syncResp), Is.True,
                    $"Синхронизация должна пройти успешно: {syncResp}");

                Assert.That(GetPortionsFrom(ConnectionString, 4), Is.EqualTo(0),
                    "Primary догнал Replica (1 -> 0)");
                Assert.That(GetPortionsFrom(ReplicaConnectionString, 4), Is.EqualTo(0));
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test16_AfterSync_WriteWorksAndReplicates()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                using (var conn = new SqlConnection(ReplicaConnectionString))
                {
                    conn.Open();
                    using var cmd = new SqlCommand(
                        "UPDATE Dishes SET AvailablePortions = 0 WHERE Id=5", conn);
                    cmd.ExecuteNonQuery();
                }

                string blocked = client.Send(_builder.BookDish(1, 1));
                Assert.That(IsSuccess(blocked), Is.False,
                    "При рассинхронизации запись должна быть запрещена");
                Assert.That(GetMessage(blocked), Does.Contain("синхронизацию").IgnoreCase);

                Assert.That(IsSuccess(client.Send(_builder.Sync())), Is.True);

                string ok = client.Send(_builder.BookDish(1, 1));
                Assert.That(IsSuccess(ok), Is.True,
                    $"После Sync запись должна быть разрешена: {ok}");

                Assert.That(GetPortionsFrom(ConnectionString, 1), Is.EqualTo(4),
                    "Primary: 5 -> 4");
                Assert.That(GetPortionsFrom(ReplicaConnectionString, 1), Is.EqualTo(4),
                    "Replica: 5 -> 4 (контрольная операция реплицирована)");

                string cmp = client.Send(_builder.Compare());
                using var doc = JsonDocument.Parse(cmp);
                Assert.That(
                    doc.RootElement.GetProperty("data").GetProperty("consistent").GetBoolean(),
                    Is.True, "После Sync Primary = Replica");
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test17_BothDown_ReturnsFriendlyError()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                client.Send(_builder.SimulateFailure("Both", true));

                string readResp = client.Send(_builder.GetDish(2, 4));
                Assert.That(IsSuccess(readResp), Is.False,
                    "При недоступности обоих — FAIL");
                Assert.That(GetMessage(readResp), Does.Contain("недоступны").IgnoreCase,
                    "Сообщение должно быть понятным пользователю");

                string writeResp = client.Send(_builder.BookDish(2, 4));
                Assert.That(IsSuccess(writeResp), Is.False,
                    "При недоступности обоих запись тоже FAIL");

                client.Send(_builder.SimulateFailure("Both", false));
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public void Test18_FullCycle_FailoverRecoverySync()
        {
            ResetBothDatabases();
            var client = MakeClient();
            try
            {
                Assert.That(IsSuccess(client.Send(_builder.BookDish(2, 4))), Is.True);
                Assert.That(GetPortionsFrom(ConnectionString, 4), Is.EqualTo(0));
                Assert.That(GetPortionsFrom(ReplicaConnectionString, 4), Is.EqualTo(0));

                client.Send(_builder.SimulateFailure("Primary", true));

                Assert.That(IsSuccess(client.Send(_builder.BookDish(2, 5))), Is.True);
                Assert.That(GetPortionsFrom(ReplicaConnectionString, 5), Is.EqualTo(0));
                Assert.That(GetPortionsFrom(ConnectionString, 5), Is.EqualTo(1),
                    "Primary не тронут, пока он недоступен");

                client.Send(_builder.RestorePrimary());

                string cmp1 = client.Send(_builder.Compare());
                using (var doc = JsonDocument.Parse(cmp1))
                    Assert.That(
                        doc.RootElement.GetProperty("data").GetProperty("consistent").GetBoolean(),
                        Is.False, "После Recovery ожидается расхождение");

                Assert.That(IsSuccess(client.Send(_builder.Sync())), Is.True);

                string cmp2 = client.Send(_builder.Compare());
                using (var doc = JsonDocument.Parse(cmp2))
                    Assert.That(
                        doc.RootElement.GetProperty("data").GetProperty("consistent").GetBoolean(),
                        Is.True, "После Sync Primary = Replica");

                Assert.That(IsSuccess(client.Send(_builder.BookDish(2, 6))), Is.True);
                Assert.That(GetPortionsFrom(ConnectionString, 6), Is.EqualTo(0));
                Assert.That(GetPortionsFrom(ReplicaConnectionString, 6), Is.EqualTo(0),
                    "Контрольная операция должна реплицироваться");
            }
            finally { client.Disconnect(); }
        }

        [Test]
        public async Task Test19_Broker_SubscribeAndPublish_Delivers()
        {
            var broker = new Broker("Test-Broker");
            var sub = new TestRecordingSubscriber("Logger", "OrderCreated");
            broker.Subscribe(sub, "OrderCreated");

            await broker.PublishAsync(new Event { EventType = "OrderCreated", EntityId = 1 });

            Assert.That(sub.Received.Count, Is.EqualTo(1));
            Assert.That(sub.Received.First().EntityId, Is.EqualTo(1));
        }

        [Test]
        public async Task Test20_Broker_UnsubscribedType_NotDelivered()
        {
            var broker = new Broker("Test-Broker");
            var sub = new TestRecordingSubscriber("Logger", "OrderCreated");
            broker.Subscribe(sub, "OrderCreated");

            await broker.PublishAsync(new Event { EventType = "OrderCancelled", EntityId = 2 });

            Assert.That(sub.Received.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task Test21_Broker_OneEvent_MultipleSubscribers()
        {
            var broker = new Broker("Test-Broker");
            var logger = new TestRecordingSubscriber("Logger", "OrderCreated");
            var stock = new TestRecordingSubscriber("StockService", "OrderCreated");
            var notify = new TestRecordingSubscriber("NotificationService", "OrderCreated");

            broker.Subscribe(logger, "OrderCreated");
            broker.Subscribe(stock, "OrderCreated");
            broker.Subscribe(notify, "OrderCreated");

            await broker.PublishAsync(new Event { EventType = "OrderCreated", EntityId = 3 });

            Assert.That(logger.Received.Count, Is.EqualTo(1));
            Assert.That(stock.Received.Count, Is.EqualTo(1));
            Assert.That(notify.Received.Count, Is.EqualTo(1));
        }

        [Test]
        public async Task Test22_Broker_MultipleTypes_OnlySubscribedDelivered()
        {
            var broker = new Broker("Test-Broker");
            var logger = new TestRecordingSubscriber("Logger", "OrderCreated", "OrderCancelled");
            var stock = new TestRecordingSubscriber("StockService", "OrderCreated");
            broker.Subscribe(logger, "OrderCreated", "OrderCancelled");
            broker.Subscribe(stock, "OrderCreated");

            await broker.PublishAsync(new Event { EventType = "OrderCreated", EntityId = 1 });
            await broker.PublishAsync(new Event { EventType = "OrderCancelled", EntityId = 2 });
            await broker.PublishAsync(new Event { EventType = "DeliveryAssigned", EntityId = 3 });

            Assert.That(logger.Received.Count, Is.EqualTo(2));
            Assert.That(stock.Received.Count, Is.EqualTo(1));
        }


        [Test]
        public async Task Test23_Broker_UnavailableSubscriber_OthersStillGetEvent()
        {
            var broker = new Broker("Test-Broker");
            var logger = new TestRecordingSubscriber("Logger", "OrderCreated");
            var stock = new TestRecordingSubscriber("StockService", "OrderCreated");
            stock.IsAvailable = false;

            broker.Subscribe(logger, "OrderCreated");
            broker.Subscribe(stock, "OrderCreated");

            try
            {
                await broker.PublishAsync(new Event { EventType = "OrderCreated", EntityId = 4 });
            }
            catch (Exception ex)
            {
                Assert.Fail($"PublishAsync не должен бросать при недоступном подписчике: {ex.Message}");
            }

            Assert.That(logger.Received.Count, Is.EqualTo(1));
            Assert.That(stock.Received.Count, Is.EqualTo(0));
        }


        [Test]
        public async Task Test24_Broker_UnavailableSubscriber_EventQueuedForRetry()
        {
            var broker = new Broker("Test-Broker");
            var sub = new TestRecordingSubscriber("StockService", "OrderCreated");
            sub.IsAvailable = false;
            broker.Subscribe(sub, "OrderCreated");

            int before = broker.RetryQueueSize;

            await broker.PublishAsync(new Event { EventType = "OrderCreated", EntityId = 5 });

            Assert.That(broker.RetryQueueSize, Is.GreaterThan(before));
        }

        [Test]
        public async Task Test25_Broker_FlushRetryQueue_DeliversAfterRecovery()
        {
            var broker = new Broker("Test-Broker");
            var sub = new TestRecordingSubscriber("StockService", "OrderCreated");
            sub.IsAvailable = false;
            broker.Subscribe(sub, "OrderCreated");

            await broker.PublishAsync(new Event { EventType = "OrderCreated", EntityId = 6 });
            Assert.That(sub.Received.Count, Is.EqualTo(0));

            sub.IsAvailable = true;
            int delivered = await broker.FlushRetryQueueAsync();

            Assert.That(delivered, Is.GreaterThanOrEqualTo(1));
            Assert.That(sub.Received.Count, Is.EqualTo(1));
        }

        [Test]
        public void Test26_Broker_SetSubscriberState_TogglesIsAvailable()
        {
            var broker = new Broker("Test-Broker");
            var sub = new TestRecordingSubscriber("Logger", "OrderCreated");
            broker.Subscribe(sub, "OrderCreated");

            broker.SetSubscriberState("Logger", false);
            var state1 = broker.GetSubscribersWithState().First(s => s.Name == "Logger");
            Assert.That(state1.IsAvailable, Is.False);

            broker.SetSubscriberState("Logger", true);
            var state2 = broker.GetSubscribersWithState().First(s => s.Name == "Logger");
            Assert.That(state2.IsAvailable, Is.True);
        }

        [Test]
        public async Task Test27_Broker_PublishWithoutSubscribers_DoesNotThrow()
        {
            var broker = new Broker("Test-Broker");

            try
            {
                await broker.PublishAsync(new Event { EventType = "NoOneCares", EntityId = 7 });
            }
            catch (Exception ex)
            {
                Assert.Fail($"PublishAsync не должен бросать при отсутствии подписчиков: {ex.Message}");
            }
        }

        [Test]
        public async Task Test28_PubSubHost_Publish_DeliversToBroker2Analytics()
        {
            if (PubSubHost.Broker1 == null)
                PubSubHost.Initialize();

            int before = PubSubHost.Analytics.Counters.TryGetValue("OrderCreated", out var v) ? v : 0;

            bool ok = await PubSubHost.PublishAsync(new Event { EventType = "OrderCreated", EntityId = 500 });
            Assert.That(ok, Is.True);

            await Task.Delay(1000);

            int after = PubSubHost.Analytics.Counters.TryGetValue("OrderCreated", out var v2) ? v2 : 0;
            Assert.That(after, Is.GreaterThan(before));
        }

        [Test]
        public async Task Test29_PubSubHost_DisabledAnalytics_NoCounter_FlushCatchesUp()
        {
            if (PubSubHost.Broker1 == null)
                PubSubHost.Initialize();

            PubSubHost.SetSubscriberState("AnalyticsService", false);

            int before = PubSubHost.Analytics.Counters.TryGetValue("OrderCancelled", out var v) ? v : 0;

            await PubSubHost.PublishAsync(new Event { EventType = "OrderCancelled", EntityId = 600 });
            await Task.Delay(700);

            int mid = PubSubHost.Analytics.Counters.TryGetValue("OrderCancelled", out var v2) ? v2 : 0;
            Assert.That(mid, Is.EqualTo(before));

            PubSubHost.SetSubscriberState("AnalyticsService", true);
            int redelivered = await PubSubHost.FlushRetriesAsync();
            await Task.Delay(700);

            int after = PubSubHost.Analytics.Counters.TryGetValue("OrderCancelled", out var v3) ? v3 : 0;
            Assert.That(redelivered, Is.GreaterThanOrEqualTo(1));
            Assert.That(after, Is.GreaterThan(before));

            PubSubHost.SetSubscriberState("AnalyticsService", true);
        }

        [Test]
        public async Task Test30_PubSubHost_DisabledLogger_OtherSubscribersWork()
        {
            if (PubSubHost.Broker1 == null)
                PubSubHost.Initialize();

            PubSubHost.SetSubscriberState("Logger", false);

            try
            {
                await PubSubHost.PublishAsync(new Event { EventType = "OrderCreated", EntityId = 700 });
            }
            catch (Exception ex)
            {
                Assert.Fail($"PublishAsync не должен бросать при выключенном Logger: {ex.Message}");
            }

            var logger = PubSubHost.Broker1.GetSubscribersWithState()
                .FirstOrDefault(s => s.Name == "Logger");
            Assert.That(logger.IsAvailable, Is.False);

            PubSubHost.SetSubscriberState("Logger", true);
        }
    }

    [TestFixture]
    [NonParallelizable]
    public class ClusterTests
    {
        private static Cluster NewCluster() => new Cluster(5);

        [Test]
        public void Test31_Cluster_Has_Five_Nodes_With_Unique_Ids()
        {
            var c = NewCluster();

            Assert.That(c.Nodes.Count, Is.EqualTo(5));
            CollectionAssert.AllItemsAreUnique(c.Nodes.Select(n => n.Id).ToList());
            CollectionAssert.AreEquivalent(
                new[] { 1, 2, 3, 4, 5 },
                c.Nodes.Select(n => n.Id).ToList());
        }

        [Test]
        public void Test32_New_Nodes_Are_Available_And_Followers()
        {
            var c = NewCluster();

            Assert.That(c.Nodes.All(n => n.Status == NodeStatus.AVAILABLE));
            Assert.That(c.Nodes.All(n => n.Role == NodeRole.FOLLOWER));
            Assert.That(c.Leader, Is.Null);
        }

        [Test]
        public void Test33_Election_Picks_Highest_Id_Available()
        {
            var c = NewCluster();
            var leader = c.ElectLeader();

            Assert.That(leader, Is.Not.Null);
            Assert.That(leader.Id, Is.EqualTo(5));
            Assert.That(leader.Role, Is.EqualTo(NodeRole.LEADER));
            Assert.That(c.Nodes.Count(n => n.Role == NodeRole.LEADER), Is.EqualTo(1));
        }

        [Test]
        public void Test34_Election_Excludes_Failed_Node()
        {
            var c = NewCluster();
            c.Find(5).Fail();

            var leader = c.ElectLeader();

            Assert.That(leader, Is.Not.Null);
            Assert.That(leader.Id, Is.EqualTo(4));
            Assert.That(c.Find(5).Role, Is.EqualTo(NodeRole.FOLLOWER));
        }

        [Test]
        public void Test35_Election_No_Available_Nodes_Returns_Null()
        {
            var c = NewCluster();
            for (int i = 1; i <= 5; i++) c.Find(i).Fail();

            var leader = c.ElectLeader();

            Assert.That(leader, Is.Null);
            Assert.That(c.Nodes.All(n => n.Role == NodeRole.FOLLOWER));
        }

        [Test]
        public void Test36_Reelection_After_Leader_Failure()
        {
            var c = NewCluster();
            c.ElectLeader();
            Assert.That(c.Leader.Id, Is.EqualTo(5));

            c.FailNode(5);

            Assert.That(c.Leader, Is.Not.Null);
            Assert.That(c.Leader.Id, Is.EqualTo(4));
            Assert.That(c.Find(5).Status, Is.EqualTo(NodeStatus.FAILED));
            Assert.That(c.Find(5).Role, Is.EqualTo(NodeRole.FOLLOWER));
            Assert.That(c.Nodes.Count(n => n.Role == NodeRole.LEADER), Is.EqualTo(1));
        }

        [Test]
        public void Test37_Heartbeat_Does_Not_Kill_Available_Nodes()
        {
            var c = NewCluster();
            c.ElectLeader();

            c.CheckAndReelectIfNeeded();

            Assert.That(c.Nodes.All(n => n.Status == NodeStatus.AVAILABLE));
            Assert.That(c.Leader.Id, Is.EqualTo(5));
        }

        [Test]
        public void Test38_Heartbeat_Reelects_After_Leader_Fail()
        {
            var c = NewCluster();
            c.ElectLeader();
            c.Find(5).Fail();

            var leader = c.CheckAndReelectIfNeeded();

            Assert.That(leader, Is.Not.Null);
            Assert.That(leader.Id, Is.EqualTo(4));
        }

        [Test]
        public void Test39_Majority_For_Five_Is_Three()
        {
            Assert.That(new Cluster(5).Majority, Is.EqualTo(3));
            Assert.That(new Cluster(4).Majority, Is.EqualTo(3));
            Assert.That(new Cluster(3).Majority, Is.EqualTo(2));
            Assert.That(new Cluster(1).Majority, Is.EqualTo(1));
        }

        [Test]
        public void Test40_Propose_All_Available_Consensus_Achieved()
        {
            var c = NewCluster();
            c.ElectLeader();

            var r = c.Propose("Version=10", voteYesForAll: true);

            Assert.That(r.Achieved, Is.True);
            Assert.That(r.Yes, Is.EqualTo(5));
            Assert.That(r.No, Is.EqualTo(0));
            Assert.That(r.NoResponse, Is.EqualTo(0));
            Assert.That(r.Majority, Is.EqualTo(3));
            Assert.That(r.Value, Is.EqualTo("Version=10"));
        }

        [Test]
        public void Test41_Propose_No_Leader_Not_Achieved()
        {
            var c = NewCluster();
            var r = c.Propose("Version=10");

            Assert.That(r.Achieved, Is.False);
            Assert.That(r.Yes, Is.EqualTo(0));
        }

        [Test]
        public void Test42_Propose_All_No_Not_Achieved()
        {
            var c = NewCluster();
            c.ElectLeader();

            var r = c.Propose("Version=10", voteYesForAll: false);

            Assert.That(r.Achieved, Is.False);
            Assert.That(r.No, Is.EqualTo(5));
            Assert.That(r.Yes, Is.EqualTo(0));
        }

        [Test]
        public void Test43_Propose_One_Failure_Consensus_Achieved()
        {
            var c = NewCluster();
            c.ElectLeader();
            c.FailNode(4);

            var r = c.Propose("Version=11");

            Assert.That(r.Achieved, Is.True);
            Assert.That(r.Yes, Is.EqualTo(4));
            Assert.That(r.NoResponse, Is.EqualTo(1));
        }

        [Test]
        public void Test44_Propose_Two_Failures_Consensus_Achieved()
        {
            var c = NewCluster();
            c.ElectLeader();
            c.FailNode(4);
            c.FailNode(5);
            c.ElectLeader();

            var r = c.Propose("Version=12");

            Assert.That(r.Achieved, Is.True);
            Assert.That(r.Yes, Is.EqualTo(3));
            Assert.That(r.Majority, Is.EqualTo(3));
        }

        [Test]
        public void Test45_Propose_Three_Failures_No_Consensus()
        {
            var c = NewCluster();
            c.ElectLeader();
            c.FailNode(3);
            c.FailNode(4);
            c.FailNode(5);
            c.ElectLeader();

            var r = c.Propose("Version=13");

            Assert.That(r.Achieved, Is.False);
            Assert.That(r.Yes, Is.EqualTo(2));
            Assert.That(r.Majority, Is.EqualTo(3));
        }

        [Test]
        public void Test46_Propose_Four_Failures_No_Consensus()
        {
            var c = NewCluster();
            c.ElectLeader();
            for (int i = 2; i <= 5; i++) c.FailNode(i);
            c.ElectLeader();

            var r = c.Propose("Version=14");

            Assert.That(r.Achieved, Is.False);
            Assert.That(r.Yes, Is.EqualTo(1));
        }

        [Test]
        public void Test47_Restore_Returns_Node_To_Follower()
        {
            var c = NewCluster();
            c.ElectLeader();
            c.FailNode(5);
            Assert.That(c.Find(5).Status, Is.EqualTo(NodeStatus.FAILED));

            c.RestoreNode(5);

            Assert.That(c.Find(5).Status, Is.EqualTo(NodeStatus.AVAILABLE));
            Assert.That(c.Find(5).Role, Is.EqualTo(NodeRole.FOLLOWER));
        }

        [Test]
        public void Test48_Restore_Does_Not_Change_Leader()
        {
            var c = NewCluster();
            c.ElectLeader();
            c.FailNode(5);
            Assert.That(c.Leader.Id, Is.EqualTo(4));

            c.RestoreNode(5);

            Assert.That(c.Leader.Id, Is.EqualTo(4));
        }

        [Test]
        public void Test49_Full_Cycle_Elect_Fail_Reelect_Propose()
        {
            var c = NewCluster();

            var leader1 = c.ElectLeader();
            Assert.That(leader1.Id, Is.EqualTo(5));

            var r1 = c.Propose("V=10");
            Assert.That(r1.Achieved, Is.True);

            c.FailNode(5);
            Assert.That(c.Leader.Id, Is.EqualTo(4));

            var r2 = c.Propose("V=11");
            Assert.That(r2.Achieved, Is.True);
            Assert.That(r2.Yes, Is.EqualTo(4));

            c.FailNode(4);
            c.FailNode(3);
            var r3 = c.Propose("V=12");

            Assert.That(r3.Achieved, Is.False);
            Assert.That(r3.Yes, Is.EqualTo(2));
        }

        [Test]
        public void Test50_Snapshot_Reflects_State()
        {
            var c = NewCluster();
            c.ElectLeader();
            c.FailNode(4);

            var snap = c.Snapshot();
            var leaderId = (int?)snap.GetType().GetProperty("LeaderId")!.GetValue(snap);
            var majority = (int)snap.GetType().GetProperty("Majority")!.GetValue(snap);

            Assert.That(leaderId, Is.EqualTo(5));
            Assert.That(majority, Is.EqualTo(3));
        }
    }
}