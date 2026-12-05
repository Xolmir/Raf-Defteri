// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Text.Json;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace RafDefteri.TestGui.Theme;

public sealed class ThemeManager : IDisposable
{
    private sealed record ThemeDocument(string? Name, Dictionary<string, string>? Colors);

    private FileSystemWatcher? _watcher;
    public string ThemeFilePath { get; }
    public string CurrentThemeName { get; private set; } = "Default";
    public event Action<string>? ThemeReloaded;

    public ThemeManager()
    {
        ThemeFilePath = ResolveThemePath();
    }

    public void LoadAndWatch()
    {
        ApplyThemeFromDisk();
        StartWatcher();
    }

    public bool ApplyThemeFromDisk()
    {
        try
        {
            if (!File.Exists(ThemeFilePath))
                return false;

            string json;
            using (var fs = new FileStream(ThemeFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var sr = new StreamReader(fs))
            {
                json = sr.ReadToEnd();
            }

            var doc = JsonSerializer.Deserialize<ThemeDocument>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });

            if (doc?.Colors is null || Application.Current is null)
                return false;

            CurrentThemeName = string.IsNullOrWhiteSpace(doc.Name) ? Path.GetFileName(ThemeFilePath) : doc.Name;

            var parsed = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
            var resources = Application.Current.Resources;

            foreach (var (key, hex) in doc.Colors)
            {
                if (Color.TryParse(hex, out var color))
                {
                    parsed[key] = color;
                    resources[key] = new SolidColorBrush(color);
                    resources[$"{key}Color"] = color;
                }
            }

            // Derived / optional backward-compatible tokens + FluentTheme internal overrides
            ApplyFluentThemeOverrides(resources, parsed);

            // Auto-switch Light/Dark RequestedThemeVariant based on BgWindow luminance (syncs OS titlebar too!)
            var bgWindow = parsed.GetValueOrDefault("BgWindow", Color.Parse("#141518"));
            var isLight = ComputeLuminance(bgWindow) > 0.5;
            Application.Current.RequestedThemeVariant = isLight ? ThemeVariant.Light : ThemeVariant.Dark;

            ThemeReloaded?.Invoke(CurrentThemeName);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void ApplyFluentThemeOverrides(Avalonia.Controls.IResourceDictionary res, Dictionary<string, Color> c)
    {
        var accent = c.GetValueOrDefault("Accent", Color.Parse("#D99B26"));
        var accentHover = c.GetValueOrDefault("AccentHover", AdjustLightness(accent, 1.12));
        var accentPressed = c.GetValueOrDefault("AccentPressed", AdjustLightness(accent, 0.88));
        var accentFg = c.GetValueOrDefault("AccentForeground", Color.Parse("#141518"));
        var focusBorder = c.GetValueOrDefault("FocusBorder", accent);

        var bgSurface = c.GetValueOrDefault("BgSurface", Color.Parse("#1E2027"));
        var isLightSurface = ComputeLuminance(bgSurface) > 0.5;
        var accentText = c.TryGetValue("AccentText", out var explicitAccentText)
            ? explicitAccentText
            : (isLightSurface ? AdjustLightness(accent, 0.58) : accent);

        var bgInput = c.GetValueOrDefault("BgInput", Color.Parse("#121317"));
        var bgHover = c.GetValueOrDefault("BgHover", Color.Parse("#272A33"));
        var bgSelected = c.GetValueOrDefault("BgSelected", Color.Parse("#2B303C"));
        var borderSubtle = c.GetValueOrDefault("BorderSubtle", Color.Parse("#2B2E38"));
        var borderStrong = c.GetValueOrDefault("BorderStrong", Color.Parse("#3B404E"));
        var textPrimary = c.GetValueOrDefault("TextPrimary", Color.Parse("#ECEFF4"));
        var textSecondary = c.GetValueOrDefault("TextSecondary", Color.Parse("#A6AEBE"));
        var textMuted = c.GetValueOrDefault("TextMuted", Color.Parse("#6E7687"));

        // Derived app tokens (backward compatible with older theme.json files)
        res["AccentHover"] = new SolidColorBrush(accentHover);
        res["AccentPressed"] = new SolidColorBrush(accentPressed);
        res["AccentText"] = new SolidColorBrush(accentText);
        res["FocusBorder"] = new SolidColorBrush(focusBorder);

        // Avalonia FluentTheme SystemAccentColor family (kills all default Windows blue accents live!)
        res["SystemAccentColor"] = accent;
        res["SystemAccentColorLight1"] = AdjustLightness(accent, 1.12);
        res["SystemAccentColorLight2"] = AdjustLightness(accent, 1.24);
        res["SystemAccentColorLight3"] = AdjustLightness(accent, 1.36);
        res["SystemAccentColorDark1"] = AdjustLightness(accent, 0.88);
        res["SystemAccentColorDark2"] = AdjustLightness(accent, 0.76);
        res["SystemAccentColorDark3"] = AdjustLightness(accent, 0.64);
        res["SystemControlHighlightAccentBrush"] = new SolidColorBrush(accent);
        res["SystemControlForegroundAccentBrush"] = new SolidColorBrush(accent);
        res["SystemControlBackgroundAccentBrush"] = new SolidColorBrush(accent);

        // TextBox states (normal, hover, focused, disabled)
        res["TextControlBackground"] = new SolidColorBrush(bgInput);
        res["TextControlBackgroundPointerOver"] = new SolidColorBrush(bgInput);
        res["TextControlBackgroundFocused"] = new SolidColorBrush(bgInput);
        res["TextControlBackgroundDisabled"] = new SolidColorBrush(bgSurface);
        res["TextControlBorderBrush"] = new SolidColorBrush(borderSubtle);
        res["TextControlBorderBrushPointerOver"] = new SolidColorBrush(borderStrong);
        res["TextControlBorderBrushFocused"] = new SolidColorBrush(focusBorder);
        res["TextControlForeground"] = new SolidColorBrush(textPrimary);
        res["TextControlForegroundPointerOver"] = new SolidColorBrush(textPrimary);
        res["TextControlForegroundFocused"] = new SolidColorBrush(textPrimary);
        res["TextControlPlaceholderForeground"] = new SolidColorBrush(textMuted);
        res["TextControlSelectionHighlightColor"] = new SolidColorBrush(Color.FromArgb(110, accent.R, accent.G, accent.B));

        // CheckBox states (unchecked, checked, hover, pressed, disabled)
        res["CheckBoxCheckBackgroundFillUnchecked"] = new SolidColorBrush(bgInput);
        res["CheckBoxCheckBackgroundFillUncheckedPointerOver"] = new SolidColorBrush(bgHover);
        res["CheckBoxCheckBackgroundFillUncheckedPressed"] = new SolidColorBrush(bgSelected);
        res["CheckBoxCheckBackgroundStrokeUnchecked"] = new SolidColorBrush(borderStrong);
        res["CheckBoxCheckBackgroundStrokeUncheckedPointerOver"] = new SolidColorBrush(focusBorder);
        res["CheckBoxCheckBackgroundFillChecked"] = new SolidColorBrush(accent);
        res["CheckBoxCheckBackgroundFillCheckedPointerOver"] = new SolidColorBrush(accentHover);
        res["CheckBoxCheckBackgroundFillCheckedPressed"] = new SolidColorBrush(accentPressed);
        res["CheckBoxCheckBackgroundStrokeChecked"] = new SolidColorBrush(accent);
        res["CheckBoxCheckBackgroundStrokeCheckedPointerOver"] = new SolidColorBrush(accentHover);
        res["CheckBoxCheckBackgroundStrokeCheckedPressed"] = new SolidColorBrush(accentPressed);
        res["CheckBoxCheckGlyphForegroundChecked"] = new SolidColorBrush(accentFg);
        res["CheckBoxCheckGlyphForegroundCheckedPointerOver"] = new SolidColorBrush(accentFg);
        res["CheckBoxCheckGlyphForegroundCheckedPressed"] = new SolidColorBrush(accentFg);

        // TabControl / TabItem active underline & header text
        res["TabItemHeaderSelectedPipeFill"] = new SolidColorBrush(accent);
        res["TabItemHeaderForegroundUnselected"] = new SolidColorBrush(textSecondary);
        res["TabItemHeaderForegroundUnselectedPointerOver"] = new SolidColorBrush(textPrimary);
        res["TabItemHeaderForegroundSelected"] = new SolidColorBrush(textPrimary);
        res["TabItemHeaderForegroundSelectedPointerOver"] = new SolidColorBrush(textPrimary);
        res["TabItemHeaderBackgroundUnselected"] = Brushes.Transparent;
        res["TabItemHeaderBackgroundUnselectedPointerOver"] = new SolidColorBrush(bgHover);
        res["TabItemHeaderBackgroundSelected"] = Brushes.Transparent;

        // ComboBox & dropdown popup states
        res["ComboBoxBackground"] = new SolidColorBrush(bgInput);
        res["ComboBoxBackgroundPointerOver"] = new SolidColorBrush(bgHover);
        res["ComboBoxBackgroundPressed"] = new SolidColorBrush(bgSelected);
        res["ComboBoxBackgroundDisabled"] = new SolidColorBrush(bgSurface);
        res["ComboBoxBorderBrush"] = new SolidColorBrush(borderSubtle);
        res["ComboBoxBorderBrushPointerOver"] = new SolidColorBrush(borderStrong);
        res["ComboBoxBorderBrushPressed"] = new SolidColorBrush(focusBorder);
        res["ComboBoxBorderBrushFocused"] = new SolidColorBrush(focusBorder);
        res["ComboBoxForeground"] = new SolidColorBrush(textPrimary);
        res["ComboBoxForegroundPointerOver"] = new SolidColorBrush(textPrimary);
        res["ComboBoxForegroundFocused"] = new SolidColorBrush(textPrimary);
        res["ComboBoxDropDownBackground"] = new SolidColorBrush(bgSurface);
        res["ComboBoxDropDownBorderBrush"] = new SolidColorBrush(borderStrong);
        res["ComboBoxItemBackgroundPointerOver"] = new SolidColorBrush(bgHover);
        res["ComboBoxItemBackgroundSelected"] = new SolidColorBrush(bgSelected);
        res["ComboBoxItemBackgroundSelectedPointerOver"] = new SolidColorBrush(bgHover);
        res["ComboBoxItemForeground"] = new SolidColorBrush(textPrimary);
        res["ComboBoxItemForegroundSelected"] = new SolidColorBrush(accentText);
        res["ComboBoxDropDownGlyphForeground"] = new SolidColorBrush(textSecondary);

        // Generic Focus Visual & ScrollBar
        res["SystemControlFocusVisualPrimaryBrush"] = new SolidColorBrush(focusBorder);
        res["SystemControlFocusVisualSecondaryBrush"] = new SolidColorBrush(bgInput);
    }

    private static double ComputeLuminance(Color c) =>
        (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    private static Color AdjustLightness(Color c, double factor)
    {
        byte Scale(byte v) => (byte)Math.Clamp((int)Math.Round(v * factor), 0, 255);
        return Color.FromArgb(c.A, Scale(c.R), Scale(c.G), Scale(c.B));
    }

    private void StartWatcher()
    {
        var dir = Path.GetDirectoryName(ThemeFilePath);
        var file = Path.GetFileName(ThemeFilePath);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            return;

        _watcher = new FileSystemWatcher(dir, file)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            EnableRaisingEvents = true
        };

        void OnChange(object _, FileSystemEventArgs __)
        {
            Task.Delay(120).ContinueWith(_ =>
            {
                Dispatcher.UIThread.Post(() => ApplyThemeFromDisk());
            });
        }

        _watcher.Changed += OnChange;
        _watcher.Created += OnChange;
        _watcher.Renamed += (_, _) => OnChange(this, new FileSystemEventArgs(WatcherChangeTypes.Changed, dir, file));
    }

    private static string ResolveThemePath()
    {
        var devCandidate = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "theme.json"));
        if (File.Exists(devCandidate))
            return devCandidate;

        return Path.Combine(AppContext.BaseDirectory, "theme.json");
    }

    public void Dispose()
    {
        _watcher?.Dispose();
    }
}
