using System.Collections.Generic;
using System.Threading.Tasks;

namespace DistributedSystem.Server.PubSub
{
    public interface ISubscriber
    {
        string Name { get; }
        IReadOnlyCollection<string> SubscribedTypes { get; }
        Task HandleAsync(Event evt);
    }
}
