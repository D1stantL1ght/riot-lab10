using System;
using System.Threading.Tasks;
using DistributedSystem.Server.PubSub.Subscribers;

namespace DistributedSystem.Server.PubSub
{
    public static class PubSubHost
    {
        public static Broker Broker1 { get; private set; }
        public static Broker Broker2 { get; private set; }
        public static Publisher Publisher { get; private set; }

        public static LoggerSubscriber Logger { get; private set; }
        public static StockServiceSubscriber Stock { get; private set; }
        public static DeliveryServiceSubscriber Delivery { get; private set; }
        public static AnalyticsSubscriber Analytics { get; private set; }

        public static void Initialize()
        {
            Broker1 = new Broker("Broker-1");
            Broker2 = new Broker("Broker-2");

            Logger = new LoggerSubscriber();
            Stock = new StockServiceSubscriber();
            Delivery = new DeliveryServiceSubscriber();
            Analytics = new AnalyticsSubscriber();

            Broker1.Subscribe(Logger, "OrderCreated", "OrderCancelled", "DeliveryAssigned", "PortionBooked");
            Broker1.Subscribe(Stock, "OrderCreated", "OrderCancelled", "PortionBooked");
            Broker1.Subscribe(Delivery, "OrderCreated", "DeliveryAssigned", "PortionBooked");

            Broker2.Subscribe(Analytics, "OrderCreated", "OrderCancelled", "DeliveryAssigned", "PortionBooked");

            Publisher = new Publisher(Broker1);
        }

        public static async Task<bool> PublishAsync(Event evt)
        {
            bool ok1 = await Publisher.PublishAsync(evt);
            try
            {
                await Broker2.PublishAsync(evt);
            }   
            catch (Exception ex)    
            {
                Console.WriteLine($"[Broker-2] FAIL: {ex.Message}");
            }
            return ok1;
        }

        public static void SetSubscriberState(string name, bool on)
        {
            Broker1.SetSubscriberState(name, on);
            Broker2.SetSubscriberState(name, on);
        }

        public static async Task<int> FlushRetriesAsync()
        {
            int n1 = await Broker1.FlushRetryQueueAsync();
            int n2 = await Broker2.FlushRetryQueueAsync();
            return n1 + n2;
        }
    }
}