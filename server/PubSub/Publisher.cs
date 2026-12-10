using System;
using System.Threading.Tasks;

namespace DistributedSystem.Server.PubSub
{
    public class Publisher
    {
        private readonly Broker _broker;
        public string Name { get; } = "Publisher";

        public Publisher(Broker broker)
        {
            _broker = broker;
        }

        public async Task<bool> PublishAsync(Event evt)
        {
            try
            {
                Log($"PUBLISH {evt}");
                await _broker.PublishAsync(evt);
                return true;
            }
            catch (Exception ex)
            {
                Log($"PUBLISH FAIL {evt}: {ex.Message}");
                return false;
            }
        }

        private void Log(string message)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {Name} -- {message}");
        }
    }
}