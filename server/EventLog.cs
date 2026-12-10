using System;
using System.Collections.Generic;

namespace DistributedSystem.Server
{
    public static class EventLog
    {
        public class EventRecord
        {
            public string Type { get; set; }
            public int OrderId { get; set; }
            public DateTime Timestamp { get; set; }
            public string Details { get; set; }
        }

        private static readonly List<EventRecord> events = new();

        public static void OrderCreated(int orderId, decimal total)
            => Add("OrderCreated", orderId, $"Сумма: {total:N2} $");

        public static void OrderConfirmed(int orderId)
            => Add("OrderConfirmed", orderId, "Заказ подтверждён");

        public static void OrderCancelled(int orderId)
            => Add("OrderCancelled", orderId, "Заказ отменён");

        public static void DeliveryAssigned(int orderId, string courier)
            => Add("DeliveryAssigned", orderId, $"Курьер: {courier}");

        public static void OrderDelivered(int orderId, string courier)
            => Add("OrderDelivered", orderId, $"Доставлено курьером: {courier}");
        public static void ReplicationSuccess(int dishId, int portions)
            => Add("ReplicationSuccess", 0, $"Dish {dishId} -> {portions} (Replica)");

        public static void ReplicationFailed(int dishId, string reason)
            => Add("ReplicationFailed", 0, $"Dish {dishId}: {reason}");

        public static void Failover(string from, string to)
            => Add("Failover", 0, $"{from} -> {to}");

        public static void Recovery(string node)
            => Add("Recovery", 0, $"{node} восстановлен");

        public static void Synchronization(bool success)
            => Add("Synchronization", 0, success ? "Primary = Replica" : "ошибка синхронизации");

        private static void Add(string type, int orderId, string details)
        {
            var record = new EventRecord
            {
                Type = type,
                OrderId = orderId,
                Timestamp = DateTime.Now,
                Details = details
            };

            events.Add(record);
            Console.WriteLine($"[EVENT] {record.Timestamp:HH:mm:ss} {type} | Заказ #{orderId} | {details}");
        }

        public static List<EventRecord> GetAll() => events;
    }
}