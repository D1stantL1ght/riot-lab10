using System;
using System.Threading.Tasks;

namespace DistributedSystem.Server.PubSub.Subscribers
{
    public class StockServiceSubscriber : SubscriberBase
    {
        public override string Name => "StockService";
        public override System.Collections.Generic.IReadOnlyCollection<string> SubscribedTypes
            => new[] { "OrderCreated", "OrderCancelled", "PortionBooked" };

        public StockServiceSubscriber() : base(3000) { }

        protected override Task OnHandleAsync(Event evt)
        {
            if (evt.EventType == "OrderCreated")
                Console.WriteLine($"[STOCK] Заказ #{evt.EntityId}: проверить остатки на складе");
            else if (evt.EventType == "OrderCancelled")
                Console.WriteLine($"[STOCK] Заказ #{evt.EntityId}: вернуть порции на склад");
            else if (evt.EventType == "PortionBooked")
                Console.WriteLine($"[STOCK] Блюдо #{evt.EntityId}: порция забронирована, остаток {evt.Data["Remaining"]}");
            return Task.CompletedTask;
        }
    }
}