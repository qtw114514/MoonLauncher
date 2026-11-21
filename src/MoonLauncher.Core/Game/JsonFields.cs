using MoonLauncher.Core.Json;

namespace MoonLauncher.Core.Game
{
    // version json 缺字段与类型不符都按缺失处理，调用方不再逐层判空
    internal static class JsonFields
    {
        internal static JNode Nav(JNode node, string key)
        {
            if (node == null || node.Type != JNodeType.Object)
            {
                return null;
            }

            return node[key];
        }

        internal static string String(JNode node, string key)
        {
            JNode value = Nav(node, key);
            return value != null && value.Type == JNodeType.String ? value.AsString() : null;
        }

        internal static int Int(JNode node, string key, int defaultValue)
        {
            JNode value = Nav(node, key);
            return value != null && value.Type == JNodeType.Number ? (int)value.AsNumber() : defaultValue;
        }

        internal static long Long(JNode node, string key, long defaultValue)
        {
            JNode value = Nav(node, key);
            return value != null && value.Type == JNodeType.Number ? (long)value.AsNumber() : defaultValue;
        }

        internal static bool Bool(JNode node, string key, bool defaultValue)
        {
            JNode value = Nav(node, key);
            return value != null && value.Type == JNodeType.Bool ? value.AsBool() : defaultValue;
        }
    }
}
