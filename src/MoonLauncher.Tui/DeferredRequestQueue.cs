using System.Collections.Generic;

namespace MoonLauncher.Tui
{
    internal sealed class DeferredRequestQueue<T>
    {
        private readonly Queue<T> _items = new Queue<T>();

        public int Count
        {
            get { return _items.Count; }
        }

        public void Enqueue(T item)
        {
            _items.Enqueue(item);
        }

        public bool TryDequeue(out T item)
        {
            if (_items.Count == 0)
            {
                item = default;
                return false;
            }

            item = _items.Dequeue();
            return true;
        }

        public void Clear()
        {
            _items.Clear();
        }
    }
}
