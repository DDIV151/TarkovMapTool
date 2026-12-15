using TarkovMapTool.Core;

namespace TarkovMapTool;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        var store = new ConfigStore();
        Application.Run(new Form1(store));
    }
}
