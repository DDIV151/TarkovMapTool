using TarkovMapTool.Core;
using TarkovMapTool.UI;

namespace TarkovMapTool;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        var store = new ConfigStore();
        Application.Run(new MainForm(store));
    }
}
