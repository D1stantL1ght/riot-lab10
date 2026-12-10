using System.Text.Json;

namespace DistributedSystem.Client
{
    public class RequestBuilder
    {
        public string CreateOrder(int customerId, int restaurantId, int[] dishIds)
        {
            var data = new { CustomerId = customerId, RestaurantId = restaurantId, DishIds = dishIds };
            return JsonSerializer.Serialize(new { operation = "create", data });
        }

        public string AddDish(int orderId, int dishId)
        {
            var data = new { OrderId = orderId, DishId = dishId };
            return JsonSerializer.Serialize(new { operation = "add", data });
        }

        public string CancelOrder(int orderId)
        {
            var data = new { OrderId = orderId };
            return JsonSerializer.Serialize(new { operation = "cancel", data });
        }

        public string AssignDelivery(int orderId, string deliveryPerson)
        {
            var data = new { OrderId = orderId, DeliveryPerson = deliveryPerson };
            return JsonSerializer.Serialize(new { operation = "delivery", data });
        }

        public string GetOrder(int orderId)
        {
            var data = new { OrderId = orderId };
            return JsonSerializer.Serialize(new { operation = "get", data });
        }

        public string GetAllOrders()
            => JsonSerializer.Serialize(new { operation = "list" });

        public string BookDish(int restaurantId, int dishId)
        {
            var data = new { RestaurantId = restaurantId, DishId = dishId };
            return JsonSerializer.Serialize(new { operation = "book", data });
        }

        public string BookDishUnsafe(int restaurantId, int dishId)
        {
            var data = new { RestaurantId = restaurantId, DishId = dishId };
            return JsonSerializer.Serialize(new { operation = "bookUnsafe", data });
        }

        public string GetTime(int delayMs = 0)
        {
            var data = new { DelayMs = delayMs };
            return JsonSerializer.Serialize(new { operation = "time", data });
        }

        public string GetDish(int restaurantId, int dishId)
        {
            var data = new { RestaurantId = restaurantId, DishId = dishId };
            return JsonSerializer.Serialize(new { operation = "getDish", data });
        }

        public string GetNodeState()
            => JsonSerializer.Serialize(new { operation = "nodeState" });

        public string SimulateFailure(string node, bool on)
        {
            var data = new { Node = node, On = on };
            return JsonSerializer.Serialize(new { operation = "simulateFailure", data });
        }

        public string RestorePrimary()
            => JsonSerializer.Serialize(new { operation = "restore" });

        public string Sync()
            => JsonSerializer.Serialize(new { operation = "sync" });

        public string Compare()
            => JsonSerializer.Serialize(new { operation = "compare" });

        public string GetAllEvents()
            => JsonSerializer.Serialize(new { operation = "events" });

        public string GetSubscribers()
            => JsonSerializer.Serialize(new { operation = "subscribers" });

        public string SetSubscriberState(string name, bool available)
        {
            var data = new { Name = name, Available = available };
            return JsonSerializer.Serialize(new { operation = "setSubscriberState", data });
        }

        public string FlushRetries()
            => JsonSerializer.Serialize(new { operation = "flushRetries" });

        public string GetAnalytics()
            => JsonSerializer.Serialize(new { operation = "analytics" });

        public string PublishEvent(string eventType, int entityId)
        {
            var data = new { EventType = eventType, EntityId = entityId };
            return JsonSerializer.Serialize(new { operation = "publishEvent", data });
        }
        public string ClusterState()
    => JsonSerializer.Serialize(new { operation = "clusterState" });

        public string ElectLeader()
            => JsonSerializer.Serialize(new { operation = "electLeader" });

        public string FailNode(int id)
        {
            var data = new { Id = id };
            return JsonSerializer.Serialize(new { operation = "failNode", data });
        }

        public string RestoreNode(int id)
        {
            var data = new { Id = id };
            return JsonSerializer.Serialize(new { operation = "restoreNode", data });
        }

        public string Heartbeat()
            => JsonSerializer.Serialize(new { operation = "heartbeat" });

        public string Propose(string value, bool voteYes = true)
        {
            var data = new { Value = value, VoteYes = voteYes };
            return JsonSerializer.Serialize(new { operation = "propose", data });
        }
    }
}