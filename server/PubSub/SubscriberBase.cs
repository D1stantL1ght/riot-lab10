using System;
using System.Threading.Tasks;

namespace DistributedSystem.Server.PubSub
{
    public abstract class SubscriberBase : ISubscriber
    {
        public abstract string Name { get; }
        public abstract System.Collections.Generic.IReadOnlyCollection<string> SubscribedTypes { get; }

        public bool IsAvailable { get; set; } = true;
        public int DelayMs { get; set; }

        protected SubscriberBase(int delayMs = 0)
        {
            DelayMs = delayMs;
        }

        public async Task HandleAsync(Event evt)
        {
            if (!IsAvailable)
                throw new InvalidOperationException($"{Name} UNAVAILABLE");

            if (DelayMs > 0)
                await Task.Delay(DelayMs);

            await OnHandleAsync(evt);
        }

        protected abstract Task OnHandleAsync(Event evt);
    }
}