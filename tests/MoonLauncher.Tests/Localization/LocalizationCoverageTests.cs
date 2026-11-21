using System;
using System.Collections.Generic;
using System.Reflection;
using MoonLauncher.Core.Localization;
using Xunit;

namespace MoonLauncher.Tests.Localization
{
    public class LocalizationCoverageTests
    {
        [Fact]
        public void EveryStringPropertyResolvesForEveryCulture()
        {
            string[] cultures = { "zh-CN", "en-US" };
            var missing = new List<string>();
            try
            {
                for (int i = 0; i < cultures.Length; i++)
                {
                    L.UseCulture(cultures[i]);
                    CollectMissing(typeof(L), string.Empty, cultures[i], missing);
                }
            }
            finally
            {
                L.UseCulture(L.FallbackCulture);
            }

            Assert.True(missing.Count == 0, string.Join("\n", missing));
        }

        private static void CollectMissing(Type type, string prefix, string culture, List<string> missing)
        {
            PropertyInfo[] properties = type.GetProperties(BindingFlags.Public | BindingFlags.Static);
            for (int i = 0; i < properties.Length; i++)
            {
                PropertyInfo property = properties[i];
                if (property.PropertyType != typeof(string) || property.GetIndexParameters().Length != 0)
                {
                    continue;
                }

                string path = prefix.Length == 0 ? type.Name + "." + property.Name : prefix + "." + property.Name;
                string value = property.GetValue(null, null) as string;
                if (string.IsNullOrEmpty(value))
                {
                    missing.Add(culture + ": " + path);
                }
            }

            Type[] nested = type.GetNestedTypes(BindingFlags.Public);
            for (int i = 0; i < nested.Length; i++)
            {
                string nestedPrefix = prefix.Length == 0 ? nested[i].Name : prefix + "." + nested[i].Name;
                CollectMissing(nested[i], nestedPrefix, culture, missing);
            }
        }
    }
}
