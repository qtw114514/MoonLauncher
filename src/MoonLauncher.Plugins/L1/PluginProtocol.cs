using System;
using System.Text;
using MoonLauncher.Core.Json;

namespace MoonLauncher.Plugins.L1
{
    internal static class PluginProtocol
    {
        public const int Version = 1;
        public const int CompatibleLauncherMajor = 0;

        public static byte[] Request(long id, string method, JNode parameters)
        {
            var root = JNode.CreateObject();
            root["jsonrpc"] = JNode.CreateString("2.0");
            root["id"] = JNode.CreateNumber(id);
            root["method"] = JNode.CreateString(method);
            root["params"] = parameters ?? JNode.CreateObject();
            return Encode(root);
        }

        public static JNode Decode(byte[] frame)
        {
            try
            {
                string text = new UTF8Encoding(false, true).GetString(frame);
                return JNode.Parse(text);
            }
            catch (Exception ex)
            {
                throw new PluginProtocolException("invalid JSON-RPC frame", ex);
            }
        }

        public static byte[] Encode(JNode value)
        {
            return new UTF8Encoding(false).GetBytes(value.Serialize());
        }

        public static long ResponseId(JNode response)
        {
            if (response == null || response.Type != JNodeType.Object
                || response["jsonrpc"] == null || response["jsonrpc"].Type != JNodeType.String
                || response["jsonrpc"].AsString() != "2.0" || response["id"] == null
                || response["id"].Type != JNodeType.Number)
            {
                throw new PluginProtocolException("invalid JSON-RPC response envelope");
            }

            foreach (var pair in response.Properties())
            {
                if (pair.Key != "jsonrpc" && pair.Key != "id" && pair.Key != "result" && pair.Key != "error")
                {
                    throw new PluginProtocolException("unknown JSON-RPC response field " + pair.Key);
                }
            }

            double number = response["id"].AsNumber();
            if (number != Math.Floor(number) || number < 1 || number > 9007199254740991d)
            {
                throw new PluginProtocolException("invalid JSON-RPC response id");
            }

            bool hasResult = response["result"] != null;
            bool hasError = response["error"] != null;
            if (hasResult == hasError)
            {
                throw new PluginProtocolException("JSON-RPC response must contain exactly one result or error");
            }

            return (long)number;
        }

        public static PluginRemoteException RemoteError(JNode error)
        {
            if (error.Type != JNodeType.Object || error["code"] == null || error["code"].Type != JNodeType.Number
                || error["message"] == null || error["message"].Type != JNodeType.String)
            {
                throw new PluginProtocolException("invalid JSON-RPC error object");
            }

            double code = error["code"].AsNumber();
            if (code != Math.Floor(code) || code < int.MinValue || code > int.MaxValue)
            {
                throw new PluginProtocolException("invalid JSON-RPC error code");
            }

            return new PluginRemoteException((int)code, error["message"].AsString());
        }
    }
}
