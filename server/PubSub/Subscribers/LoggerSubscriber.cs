using System;
using System.Threading.Tasks;
using System.Linq;

namespace DistributedSystem.Server.PubSub.Subscribers
{
    public class LoggerSubscriber : SubscriberBase
    {
        public override string Name => "Logger";
        public override System.Collections.Generic.IReadOnlyCollection<string> SubscribedTypes
            => new[] { "OrderCreated", "OrderCancelled", "DeliveryAssigned", "PortionBooked" };

        public LoggerSubscriber() : base(1000) { }

        protected override Task OnHandleAsync(Event evt)
        {
            Console.WriteLine($"[LOG] {evt.Timestamp:HH:mm:ss.fff} {evt.EventType} #{evt.EntityId} " +
                              $"({string.Join(", ", evt.Data.Select(kv => $"{kv.Key}={kv.Value}"))})");
            return Task.CompletedTask;
        }
    }
}