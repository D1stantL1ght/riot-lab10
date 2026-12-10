using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;

namespace DistributedSystem.Server.PubSub.Subscribers
{
    public class AnalyticsSubscriber : SubscriberBase
    {
        public override string Name => "AnalyticsService";
        public override System.Collections.Generic.IReadOnlyCollection<string> SubscribedTypes
            => new[] { "OrderCreated", "OrderCancelled", "DeliveryAssigned", "PortionBooked" };

        public ConcurrentDictionary<string, int> Counters { get; } = new();

        public AnalyticsSubscriber() : base(0) { }

        protected override Task OnHandleAsync(Event evt)
        {
            Counters.AddOrUpdate(evt.EventType, 1, (_, old) => old + 1);
            Console.WriteLine($"[ANALYTICS] {evt.EventType} #{evt.EntityId} " +
                              $"| total {evt.EventType} = {Counters[evt.EventType]}");
            return Task.CompletedTask;
        }

        public string GetReport()
        {
            var lines = new System.Text.StringBuilder();
            lines.AppendLine($"Analytics: {string.Join(", ", Counters.Select(kv => $"{kv.Key}={kv.Value}"))}");
            return lines.ToString();
        }
    }
}