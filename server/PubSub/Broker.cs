using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DistributedSystem.Server.PubSub
{
    public class Broker
    {
        public string Name { get; }

        private readonly ConcurrentDictionary<string, List<ISubscriber>> _subscriptions = new();
        private readonly ConcurrentQueue<(Event Event, ISubscriber Subscriber)> _retryQueue = new();

        public int MaxRetries { get; set; } = 3;

        public Broker(string name = "Broker")
        {
            Name = name;
        }

        public void Subscribe(ISubscriber subscriber, params string[] eventTypes)
        {
            foreach (var type in eventTypes)
            {
                var list = _subscriptions.GetOrAdd(type, _ => new List<ISubscriber>());
                lock (list)
                {
                    if (!list.Contains(subscriber))
                        list.Add(subscriber);
                }
            }
            Log($"SUBSCRIBE {subscriber.Name} -> [{string.Join(", ", eventTypes)}]");
        }

        public void SetSubscriberState(string subscriberName, bool available)
        {
            foreach (var kv in _subscriptions)
                lock (kv.Value)
                {
                    foreach (var s in kv.Value.OfType<SubscriberBase>())
                        if (s.Name == subscriberName)
                            s.IsAvailable = available;
                }
            Log($"SET STATE {subscriberName} -> {(available ? "AVAILABLE" : "UNAVAILABLE")}");
        }

        public async Task PublishAsync(Event evt)
        {
            Log($"EVENT RECEIVED: {evt}");

            if (!_subscriptions.TryGetValue(evt.EventType, out var list) || list.Count == 0)
            {
                Log($"NO SUBSCRIBERS for {evt.EventType}");
                return;
            }

            ISubscriber[] snapshot;
            lock (list) snapshot = list.ToArray();

            var tasks = snapshot.Select(s => DeliverWithRetryAsync(evt, s)).ToArray();
            await Task.WhenAll(tasks);

            Log($"DELIVERY COMPLETE: {evt.EventType} -> {snapshot.Length} subscribers");
        }

        private async Task DeliverWithRetryAsync(Event evt, ISubscriber subscriber)
        {
            for (int attempt = 1; attempt <= MaxRetries; attempt++)
            {
                Log($"-> {subscriber.Name} (attempt {attempt})");
                try
                {
                    await subscriber.HandleAsync(evt);
                    Log($"{subscriber.Name} -> SUCCESS");
                    return;
                }
                catch (Exception ex)
                {
                    Log($"{subscriber.Name} -> FAIL: {ex.Message}");
                    if (attempt == MaxRetries)
                    {
                        _retryQueue.Enqueue((evt, subscriber));
                        Log($"{subscriber.Name} -> QUEUED for retry later");
                    }
                    else
                    {
                        await Task.Delay(200);
                    }
                }
            }
        }

        public async Task<int> FlushRetryQueueAsync()
        {
            int delivered = 0;
            while (_retryQueue.TryDequeue(out var item))
            {
                try
                {
                    await item.Subscriber.HandleAsync(item.Event);
                    Log($"{item.Subscriber.Name} -> RETRY SUCCESS");
                    delivered++;
                }
                catch (Exception ex)
                {
                    Log($"{item.Subscriber.Name} -> RETRY FAIL: {ex.Message}");
                    _retryQueue.Enqueue(item);
                    break;
                }
            }
            return delivered;
        }

        public int RetryQueueSize => _retryQueue.Count;

        public IEnumerable<string> GetSubscribers(string eventType)
        {
            if (_subscriptions.TryGetValue(eventType, out var list))
                lock (list) return list.Select(s => s.Name).ToList();
            return Enumerable.Empty<string>();
        }

        public IEnumerable<string> GetAllSubscribers()
        {
            return _subscriptions.Values
                .SelectMany(l => { lock (l) return l.ToList(); })
                .Select(s => s.Name)
                .Distinct()
                .ToList();
        }

        private void Log(string message)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {Name} -- {message}");
        }

        public IEnumerable<(string Name, bool IsAvailable)> GetSubscribersWithState()
        {
            var result = new List<(string, bool)>();
            foreach (var kv in _subscriptions)
            {
                lock (kv.Value)
                {
                    foreach (var s in kv.Value)
                    {
                        if (!result.Any(r => r.Item1 == s.Name))
                        {
                            bool available = s is SubscriberBase sb ? sb.IsAvailable : true;
                            result.Add((s.Name, available));
                        }
                    }
                }
            }
            return result;
        }
    }
}