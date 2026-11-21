using System;
using System.Collections.Generic;

namespace MoonLauncher.Core.Multiplayer
{
    public sealed class RtaEventDeduplicator
    {
        private readonly int _capacity;
        private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);
        private readonly Queue<string> _order = new Queue<string>();

        public RtaEventDeduplicator(int capacity)
        {
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException("capacity");
            }

            _capacity = capacity;
        }

        public bool TryAccept(RtaEvent value)
        {
            if (value == null || value.Data == null || string.IsNullOrEmpty(value.SubscriptionId))
            {
                return false;
            }

            string fingerprint = value.SubscriptionId + "\n" + value.Data.Serialize();
            lock (_seen)
            {
                if (!_seen.Add(fingerprint))
                {
                    return false;
                }

                _order.Enqueue(fingerprint);
                while (_order.Count > _capacity)
                {
                    _seen.Remove(_order.Dequeue());
                }

                return true;
            }
        }
    }
}
