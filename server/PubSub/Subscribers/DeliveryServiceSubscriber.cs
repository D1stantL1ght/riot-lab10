using System;
using System.Threading.Tasks;

namespace DistributedSystem.Server.PubSub.Subscribers
{
    public class DeliveryServiceSubscriber : SubscriberBase
    {
        public override string Name => "DeliveryService";
        public override System.Collections.Generic.IReadOnlyCollection<string> SubscribedTypes
            => new[] { "DeliveryAssigned", "OrderCreated", "PortionBooked" };

        public DeliveryServiceSubscriber() : base(2000) { }

        protected override Task OnHandleAsync(Event evt)
        {
            if (evt.EventType == "DeliveryAssigned")
                Console.WriteLine($"[DELIVERY] Заказ #{evt.EntityId}: курьер назначен, готовим маршрут");
            else if (evt.EventType == "OrderCreated")
                Console.WriteLine($"[DELIVERY] Заказ #{evt.EntityId}: получен, ожидаем назначения курьера");
            return Task.CompletedTask;
        }
    }
}