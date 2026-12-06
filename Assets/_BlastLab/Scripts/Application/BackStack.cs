using System.Collections.Generic;

namespace BlastLab.Application
{
    /// <summary>
    /// Handlers asked about the back button before the game flow, newest first. A scene adds its handlers when it is
    /// connected and removes them when it is destroyed. Does not allocate when handling a press.
    /// </summary>
    public sealed class BackStack
    {
        private readonly List<IBackHandler> handlers = new List<IBackHandler>();

        public int Count => handlers.Count;

        /// <summary>Adds the handler on top. Adding the same handler again does nothing.</summary>
        public void Add(IBackHandler handler)
        {
            if (handler == null || handlers.Contains(handler)) return;
            handlers.Add(handler);
        }

        public void Remove(IBackHandler handler) => handlers.Remove(handler);

        /// <summary>Asks the handlers, newest first. Returns true when one of them consumed the press.</summary>
        public bool TryHandle()
        {
            for (var i = handlers.Count - 1; i >= 0; i--)
                if (handlers[i].TryHandleBack()) return true;
            return false;
        }
    }
}
