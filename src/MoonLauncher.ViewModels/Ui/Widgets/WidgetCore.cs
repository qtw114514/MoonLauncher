using System;
using System.Threading.Tasks;

namespace MoonLauncher.ViewModels.Ui.Widgets
{
    public abstract class WidgetCore : ViewModelBase
    {
        protected WidgetCore(string id, TimeSpan interval)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentNullException("id");
            }

            if (interval <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("interval");
            }

            Id = id;
            Interval = interval;
        }

        public event EventHandler Changed;

        public string Id { get; private set; }

        public abstract string Title { get; }

        public TimeSpan Interval { get; protected set; }

        public abstract Task TickAsync();

        internal virtual void RefreshView()
        {
            RaisePropertyChanged(string.Empty);
        }

        protected void NotifyChanged()
        {
            var handler = Changed;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }
}
