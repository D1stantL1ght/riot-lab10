using System;
using System.Collections.Generic;

namespace DistributedSystem.Server.PubSub
{
    public class Event
    {
        public string EventType { get; set; }
        public int EntityId { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.Now;
        public Dictionary<string, object> Data { get; set; } = new();

        public override string ToString()
        {
            return $"{EventType} #{EntityId} @ {Timestamp:HH:mm:ss.fff}";
        }
    }
}