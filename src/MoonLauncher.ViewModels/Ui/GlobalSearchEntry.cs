using System;

namespace MoonLauncher.ViewModels.Ui
{
    public sealed class GlobalSearchEntry : ViewModelBase
    {
        private readonly Func<string> _name;
        private readonly Func<string> _hint;

        public GlobalSearchEntry(string pageKey, string section, Func<string> name, Func<string> hint)
        {
            PageKey = pageKey;
            Section = section;
            _name = name;
            _hint = hint;
        }

        public string PageKey { get; private set; }

        public string Section { get; private set; }

        public string Name
        {
            get { return _name(); }
        }

        public string Hint
        {
            get { return _hint(); }
        }

        public bool Matches(string query)
        {
            return string.IsNullOrEmpty(query) ||
                Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                Hint.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal void Refresh()
        {
            RaisePropertyChanged("Name");
            RaisePropertyChanged("Hint");
        }
    }
}
