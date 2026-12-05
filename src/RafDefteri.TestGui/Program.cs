// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Avalonia;

namespace RafDefteri.TestGui;

internal static class Program
{
    public static bool AutoStartSandbox { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        AutoStartSandbox = args.Any(a => string.Equals(a, "--auto-sandbox", StringComparison.OrdinalIgnoreCase));
        var avaloniaArgs = args.Where(a => !string.Equals(a, "--auto-sandbox", StringComparison.OrdinalIgnoreCase)).ToArray();

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(avaloniaArgs);
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "startup-error.log"), ex.ToString());
            throw;
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
