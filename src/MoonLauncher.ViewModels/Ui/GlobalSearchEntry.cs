using System;

namespace MoonLauncher.ViewModels.Ui
{
    public sealed class GlobalSearchEntry : ViewModelBase
    {
        private readonly Func<string> _name;
        private readonly Func<string> _hint;
        private readonly Func<string> _category;
        private readonly Action _execute;

        public GlobalSearchEntry(string pageKey, string section, Func<string> name, Func<string> hint)
            : this(pageKey, section, name, hint, null, null)
        {
        }

        public GlobalSearchEntry(
            string pageKey,
            string section,
            Func<string> name,
            Func<string> hint,
            Func<string> category,
            Action execute = null)
        {
            PageKey = pageKey;
            Section = section;
            _name = name;
            _hint = hint;
            _category = category;
            _execute = execute;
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

        public string Category
        {
            get { return _category == null ? string.Empty : _category(); }
        }

        public bool HasCategory
        {
            get { return !string.IsNullOrEmpty(Category); }
        }

        internal Action ExecuteAction
        {
            get { return _execute; }
        }

        public bool Matches(string query)
        {
            return string.IsNullOrEmpty(query)
                || Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                || Hint.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                || Category.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal void Refresh()
        {
            RaisePropertyChanged("Name");
            RaisePropertyChanged("Hint");
            RaisePropertyChanged("Category");
            RaisePropertyChanged("HasCategory");
        }
    }
}
