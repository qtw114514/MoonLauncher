using System;
using System.Collections.Generic;

namespace MoonLauncher.Abstractions.Plugins
{
    public sealed class WidgetFetchResult
    {
        public WidgetFetchResult(
            IDictionary<string, string> values = null,
            IDictionary<string, IList<IDictionary<string, string>>> lists = null)
        {
            Values = values ?? new Dictionary<string, string>(StringComparer.Ordinal);
            Lists = lists ?? new Dictionary<string, IList<IDictionary<string, string>>>(StringComparer.Ordinal);
        }

        public IDictionary<string, string> Values { get; private set; }

        public IDictionary<string, IList<IDictionary<string, string>>> Lists { get; private set; }
    }
}
