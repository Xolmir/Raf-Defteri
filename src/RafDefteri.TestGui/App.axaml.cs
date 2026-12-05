// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using RafDefteri.TestGui.Theme;

namespace RafDefteri.TestGui;

public partial class App : Application
{
    public ThemeManager ThemeManager { get; } = new();

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        ThemeManager.LoadAndWatch();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var win = new MainWindow(ThemeManager);
            desktop.MainWindow = win;
            desktop.ShutdownRequested += (_, _) =>
            {
                win.ShutdownCleanup();
                ThemeManager.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
