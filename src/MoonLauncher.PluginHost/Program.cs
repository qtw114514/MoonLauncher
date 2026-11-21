using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace MoonLauncher.PluginHost;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length != 2 || args[0] != "--protocol" || !int.TryParse(args[1], out int protocol))
        {
            Console.Error.WriteLine("usage: MoonLauncher.PluginHost --protocol <version>");
            return 2;
        }

        Stream protocolOutput = Console.OpenStandardOutput();
        Console.SetOut(Console.Error);
        Console.InputEncoding = new UTF8Encoding(false);
        try
        {
            var server = new HostServer(Console.OpenStandardInput(), protocolOutput, protocol);
            await server.RunAsync();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
