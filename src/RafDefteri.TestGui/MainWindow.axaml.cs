// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RafDefteri.TestGui.Models;
using RafDefteri.TestGui.Services;
using RafDefteri.TestGui.Theme;

namespace RafDefteri.TestGui;

public partial class MainWindow : Window
{
    private readonly ThemeManager _themeManager;
    private readonly ServerDiscoveryService _discovery = new();
    private readonly IsolatedServerManager _sandbox = new();
    private readonly RequestRunnerService _runner = new();
    private readonly CollectionStorageService _storage = new(BuiltInCollections.CreateDefaultGroups);
    private readonly LocalizationManager _loc = new();

    private List<TestGroup> _groups;
    private readonly List<DiscoveredServer> _servers = [];
    private readonly Dictionary<string, List<ExecutionResult>> _historyByServer = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _variables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["baseUrl"] = "http://127.0.0.1:5000",
        ["accessToken"] = "",
        ["refreshToken"] = "",
        ["lastLoanId"] = "1",
        ["lastDebtId"] = "1",
        ["lastBookId"] = "1",
        ["lastAuthorId"] = "1",
        ["lastMemberId"] = "1",
        ["lastWarningId"] = "1"
    };

    private DiscoveredServer? _activeServer;
    private ApiRequestItem? _selectedRequest;
    private TestGroup? _selectedGroup;
    private ExecutionResult? _lastResult;
    private bool _suppressEditorEvents;
    private bool _suppressUrlSync;
    // A pending discovery must finish before a run starts, and vice versa.
    private bool IsBusy
    {
        get => !Workspace.IsEnabled;
        set => Workspace.IsEnabled = !value;
    }

    public MainWindow() : this(new ThemeManager()) { }

    public MainWindow(ThemeManager themeManager)
    {
        _themeManager = themeManager;
        InitializeComponent();

        _storage.StatusChanged += UpdateStorageNotice;
        _groups = _storage.LoadOrDefault();
        _themeManager.ThemeReloaded += name =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                FooterThemeText.Text = $"{name} · {Path.GetFileName(_themeManager.ThemeFilePath)}";
                RebuildGroupsSidebar();
                if (_lastResult is not null)
                    RenderExecutionResult(_lastResult);
            });
        };

        FooterThemeText.Text = $"{_themeManager.CurrentThemeName} · {Path.GetFileName(_themeManager.ThemeFilePath)}";

        if (_groups.Count > 0 && _groups[0].Items.Count > 0)
            SelectRequest(_groups[0], _groups[0].Items[0]);

        ApplyLocalization();
        RebuildGroupsSidebar();
        RebuildVarsPanel();

        Opened += async (_, _) =>
        {
            if (Program.AutoStartSandbox)
                await StartSandboxAsync();
            else
                await ScanPortsAsync();
        };
        Closing += (_, _) => ShutdownCleanup();
    }

    private void OnToggleLanguageClick(object? sender, RoutedEventArgs e)
    {
        _loc.Toggle();
        ApplyLocalization();
        RebuildHistoryPanel();
        if (_lastResult is not null)
            RenderExecutionResult(_lastResult);
    }

    private void ApplyLocalization()
    {
        UpdateStorageNotice();
        Title = _loc.T("WindowTitle");
        LangBtn.Content = _loc.CurrentLanguage.ToUpperInvariant();
        ServerCombo.PlaceholderText = _loc.T("ServerPlaceholder");
        ScanPortsBtn.Content = _loc.T("ScanPorts");
        ToggleSandboxBtn.Content = _sandbox.IsRunning ? _loc.T("StopSandbox") : _loc.T("StartSandbox");
        ResetDbBtn.Content = _loc.T("ResetDb");
        AutoResetDbCheck.Content = _loc.T("CleanDb");
        ReloadThemeBtn.Content = _loc.T("ReloadTheme");
        SearchBox.Watermark = _loc.T("SearchPlaceholder");
        AddRequestBtn.Content = _loc.T("AddRequest");
        AddGroupBtn.Content = _loc.T("AddGroup");
        ResetGroupsBtn.Content = _loc.T("ResetGroups");
        RequestNameBox.Watermark = _loc.T("RequestNamePlaceholder");
        RoleLabel.Text = _loc.T("RoleLabel");
        ExpectedLabel.Text = _loc.T("ExpectedLabel");
        SendBtn.Content = _loc.T("Send");
        TabParams.Header = _loc.T("TabParams");
        TabBody.Header = _loc.T("TabBody");
        TabAuth.Header = _loc.T("TabAuth");
        TabHeaders.Header = _loc.T("TabHeaders");
        TabVars.Header = _loc.T("TabVars");
        TabResponse.Header = _loc.T("TabResponse");
        ResponseHeadersTab.Header = _lastResult is null
            ? _loc.T("TabRespHeaders")
            : $"{_loc.T("TabRespHeaders")} ({_lastResult.Headers.Count})";
        HistoryTab.Header = $"{_loc.T("TabHistory")} ({GetHistory(ActiveServerKey).Count})";
        AddParamBtn.Content = _loc.T("AddParam");
        FormatBodyBtn.Content = _loc.T("FormatJson");
        ManualTokenLabel.Text = _loc.T("ManualTokenLabel");
        CorruptTokenBtn.Content = _loc.T("CorruptToken");
        AddHeaderBtn.Content = _loc.T("AddHeader");
        AddIdemHeaderBtn.Content = _loc.T("AddIdemHeader");
        AddVarBtn.Content = _loc.T("AddVar");
        CopyResponseBtn.Content = _loc.T("Copy");
        ClearHistoryBtn.Content = _loc.T("Clear");
        ReplayBadgeText.Text = _loc.T("ReplayBadge");
        RoleItemNone.Content = _loc.T("RoleNone");
        RoleItemUye.Content = _loc.T("RoleUye");
        RoleItemGorevli.Content = _loc.T("RoleGorevli");
        RoleItemYonetici.Content = _loc.T("RoleYonetici");
        RoleItemManual.Content = _loc.T("RoleManual");
        if (ModeCombo.Items.Count >= 2)
        {
            if (ModeCombo.Items[0] is ComboBoxItem c0) c0.Content = _loc.T("ModeRaw");
            if (ModeCombo.Items[1] is ComboBoxItem c1) c1.Content = _loc.T("ModeSdk");
        }

        // Force Avalonia ComboBox SelectionBoxItem to refresh its displayed text
        _suppressEditorEvents = true;
        try
        {
            var rIdx = RoleCombo.SelectedIndex;
            RoleCombo.SelectedIndex = -1;
            RoleCombo.SelectedIndex = rIdx;

            var mIdx = ModeCombo.SelectedIndex;
            ModeCombo.SelectedIndex = -1;
            ModeCombo.SelectedIndex = mIdx;
        }
        finally
        {
            _suppressEditorEvents = false;
        }

        if (_activeServer is null)
        {
            SetEnvBadge(_loc.T("NoServerBadge"), isProd: true);
            FooterStatusText.Text = _loc.T("StatusNoServers");
        }
        else
        {
            SetEnvBadge(_activeServer.BadgeText, _activeServer.IsProduction);
        }
    }

    private void UpdateStorageNotice()
    {
        StorageNotice.IsVisible = _storage.SaveError != null || _storage.BackupPath != null;
        StorageNotice.Text = _storage.SaveError is { } error
            ? _loc.F("SaveError", _storage.FilePath, error)
            : _storage.BackupPath is { } backup ? _loc.F("Recovered", backup) : "";
    }

    public void ShutdownCleanup()
    {
        _storage.Save(_groups);
        _sandbox.Dispose();
        _runner.Dispose();
    }

    private string ActiveServerKey => _variables.GetValueOrDefault("baseUrl", "").TrimEnd('/');

    private List<ExecutionResult> GetHistory(string key)
    {
        if (!_historyByServer.TryGetValue(key, out var list))
        {
            list = [];
            _historyByServer[key] = list;
        }
        return list;
    }

    // ==================== SERVER DISCOVERY & SANDBOX ====================

    private async void OnScanPortsClick(object? sender, RoutedEventArgs e) => await ScanPortsAsync();

    private async Task ScanPortsAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            await RefreshServersAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RefreshServersAsync(string? preferUrl = null)
    {
        FooterStatusText.Text = "Portlar taranıyor...";
        var found = await _discovery.ScanLocalRafDefteriServersAsync(_sandbox.BaseUrl);
        _servers.Clear();
        _servers.AddRange(found);

        ServerCombo.Items.Clear();
        foreach (var s in _servers)
            ServerCombo.Items.Add(s.DisplayLabel);

        if (_servers.Count > 0)
        {
            var target = preferUrl ?? _activeServer?.BaseUrl ?? _variables.GetValueOrDefault("baseUrl", "");
            var idx = _servers.FindIndex(s => string.Equals(s.BaseUrl, target, StringComparison.OrdinalIgnoreCase));
            ServerCombo.SelectedIndex = idx >= 0 ? idx : 0;
            ApplySelectedServer(_servers[ServerCombo.SelectedIndex]);
            FooterStatusText.Text = $"{_servers.Count} sunucu bulundu.";
        }
        else
        {
            _activeServer = null;
            ResetDbBtn.IsEnabled = false;
            SetEnvBadge(_loc.T("NoServerBadge"), isProd: true);
            FooterStatusText.Text = _loc.T("StatusNoServers");
        }
    }

    private void OnServerSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ServerCombo.SelectedIndex >= 0 && ServerCombo.SelectedIndex < _servers.Count)
            ApplySelectedServer(_servers[ServerCombo.SelectedIndex]);
    }

    private void ApplySelectedServer(DiscoveredServer server)
    {
        var changed = !string.Equals(_activeServer?.BaseUrl, server.BaseUrl, StringComparison.OrdinalIgnoreCase);
        _activeServer = server;
        _variables["baseUrl"] = server.BaseUrl;
        ResetDbBtn.IsEnabled = server.SupportsReset;
        SetEnvBadge(server.BadgeText, server.IsProduction);

        if (changed)
        {
            _runner.ClearRoleTokenCache();
            _variables["accessToken"] = "";
            _variables["refreshToken"] = "";
            foreach (var g in _groups)
                g.ClearRuntimeState();
            RebuildGroupsSidebar();
            RebuildHistoryPanel();
            ClearResponseDisplay();
        }

        RebuildVarsPanel();
        FooterStatusText.Text = server.IsProduction
            ? $"ÜRETİM: {server.BaseUrl} ({server.Instance})"
            : $"{server.BaseUrl} · {server.Instance} ({server.Environment})";
    }

    private void ClearResponseDisplay()
    {
        _lastResult = null;
        StatusPillText.Text = "—";
        StatusPillText.Foreground = GetBrush("TextSecondary");
        VerdictBadgeBorder.IsVisible = false;
        ReplayBadge.IsVisible = false;
        DurationText.Text = "";
        SizeText.Text = "";
        ResponseBodyBox.Text = "";
        ResponseHeadersPanel.Children.Clear();
        ResponseHeadersTab.Header = "Headers";
    }

    private void SetEnvBadge(string text, bool isProd)
    {
        EnvBadgeText.Text = text;
        EnvBadgeBorder.Background = GetBrush(isProd ? "EnvProdBg" : "EnvTestBg");
        EnvBadgeText.Foreground = GetBrush(isProd ? "EnvProdFg" : "EnvTestFg");
    }

    private async void OnToggleSandboxClick(object? sender, RoutedEventArgs e)
    {
        if (_sandbox.IsRunning)
        {
            _sandbox.Stop();
            ToggleSandboxBtn.Content = _loc.T("StartSandbox");
            FooterStatusText.Text = _loc.T("StatusSandboxStopped");
            await ScanPortsAsync();
            return;
        }

        await StartSandboxAsync();
    }

    private async Task StartSandboxAsync()
    {
        if (_sandbox.IsRunning || IsBusy) return;
        IsBusy = true;
        ToggleSandboxBtn.Content = _loc.T("StartingSandbox");
        try
        {
            var (url, _) = await _sandbox.StartIsolatedTestServerAsync();
            ToggleSandboxBtn.Content = _loc.T("StopSandbox");
            await RefreshServersAsync(preferUrl: url);
            FooterStatusText.Text = string.Format(_loc.T("StatusSandboxReady"), url);
        }
        catch (Exception ex)
        {
            ToggleSandboxBtn.Content = _loc.T("StartSandbox");
            FooterStatusText.Text = $"Hata: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async void OnResetDbClick(object? sender, RoutedEventArgs e)
    {
        if (_activeServer is null || !_activeServer.SupportsReset || IsBusy) return;
        IsBusy = true;
        try
        {
            var (ok, msg) = await _runner.ResetTestingDatabaseAsync(_activeServer.BaseUrl);
            if (ok)
            {
                foreach (var g in _groups) g.ClearRuntimeState();
                RebuildGroupsSidebar();
                ClearResponseDisplay();
            }
            FooterStatusText.Text = msg;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OnModeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (FooterStatusText is not null)
            FooterStatusText.Text = IsSdkMode ? "Mod: SDK" : "Mod: Raw HTTP";
    }

    private bool IsSdkMode => ModeCombo?.SelectedIndex == 1;

    // ==================== THEME ====================

    private void OnReloadThemeClick(object? sender, RoutedEventArgs e)
    {
        var ok = _themeManager.ApplyThemeFromDisk();
        FooterStatusText.Text = ok ? $"Tema yüklendi: {_themeManager.CurrentThemeName}" : "theme.json okunamadı.";
    }

    private void OnOpenThemeFileClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (OperatingSystem.IsLinux())
            {
                Process.Start(new ProcessStartInfo { FileName = "xdg-open", ArgumentList = { _themeManager.ThemeFilePath }, UseShellExecute = false });
            }
            else
            {
                Process.Start(new ProcessStartInfo { FileName = _themeManager.ThemeFilePath, UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            FooterStatusText.Text = ex.Message;
        }
    }

    // ==================== SIDEBAR: GROUPS & REQUESTS ====================

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e) => RebuildGroupsSidebar();

    private void OnAddCustomRequestClick(object? sender, RoutedEventArgs e)
    {
        var target = _selectedGroup ?? _groups[0];
        var item = new ApiRequestItem
        {
            Name = $"Yeni İstek #{target.Items.Count + 1}",
            Method = "GET",
            Url = "{{baseUrl}}/api/v1/health",
            AutoAuthRole = "Gorevli",
            ExpectedStatus = 200
        };
        target.Items.Add(item);
        target.IsExpanded = true;
        _storage.Save(_groups);
        SelectRequest(target, item);
        RebuildGroupsSidebar();
    }

    private void OnAddCustomGroupClick(object? sender, RoutedEventArgs e)
    {
        var group = new TestGroup
        {
            Name = $"Özel Grup #{_groups.Count + 1}",
            IsScenario = true,
            ResetDbBeforeRun = true,
            IsExpanded = true
        };
        var item = new ApiRequestItem
        {
            Name = "1. Sağlık Kontrolü",
            Method = "GET",
            Url = "{{baseUrl}}/api/v1/health",
            AutoAuthRole = "None",
            ExpectedStatus = 200
        };
        group.Items.Add(item);
        _groups.Add(group);
        _storage.Save(_groups);
        SelectRequest(group, item);
        RebuildGroupsSidebar();
    }

    private void OnResetCollectionsClick(object? sender, RoutedEventArgs e)
    {
        _groups = _storage.ResetToDefaults();
        SelectRequest(_groups[0], _groups[0].Items[0]);
        RebuildGroupsSidebar();
        FooterStatusText.Text = "Varsayılan test grupları geri yüklendi.";
    }

    private void RebuildGroupsSidebar()
    {
        GroupsContainer.Children.Clear();
        var filter = SearchBox.Text?.Trim() ?? string.Empty;

        foreach (var group in _groups)
        {
            var matching = string.IsNullOrEmpty(filter)
                ? group.Items.ToList()
                : group.Items.Where(i =>
                    i.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    i.Url.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    i.Method.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    group.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

            if (matching.Count == 0 && !string.IsNullOrEmpty(filter))
                continue;

            var card = new Border
            {
                Background = GetBrush("BgSurface"),
                BorderBrush = GetBrush("BorderSubtle"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 6)
            };

            var stack = new StackPanel { Spacing = 3 };

            // Header: toggle | summary badge | ALWAYS-VISIBLE ▶ button
            var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };

            var toggleBtn = new Button
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(2, 2),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 5,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = (group.IsExpanded || !string.IsNullOrEmpty(filter)) ? "▾" : "▸",
                            FontSize = 11,
                            Foreground = GetBrush("TextMuted")
                        },
                        new TextBlock
                        {
                            Text = group.Name,
                            FontSize = 12,
                            FontWeight = FontWeight.SemiBold,
                            Foreground = group.IsScenario ? GetBrush("AccentText") : GetBrush("TextPrimary"),
                            TextTrimming = TextTrimming.CharacterEllipsis
                        }
                    }
                }
            };
            var capturedGroup = group;
            toggleBtn.Click += (_, _) =>
            {
                capturedGroup.IsExpanded = !capturedGroup.IsExpanded;
                RebuildGroupsSidebar();
            };
            Grid.SetColumn(toggleBtn, 0);
            header.Children.Add(toggleBtn);

            if (!string.IsNullOrEmpty(group.RunSummary))
            {
                var summaryPill = new Border
                {
                    Background = group.LastAllPassed == true ? GetBrush("EnvTestBg") : GetBrush("EnvProdBg"),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6, 2),
                    Margin = new Thickness(4, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = group.RunSummary,
                        FontSize = 10.5,
                        FontWeight = FontWeight.Bold,
                        Foreground = group.LastAllPassed == true ? GetBrush("EnvTestFg") : GetBrush("EnvProdFg")
                    }
                };
                Grid.SetColumn(summaryPill, 1);
                header.Children.Add(summaryPill);
            }

            var playBtn = new Button
            {
                Classes = { "subtle" },
                Content = "▶",
                Padding = new Thickness(7, 2),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };
            playBtn.Click += async (_, _) => await RunGroupAsync(capturedGroup);
            Grid.SetColumn(playBtn, 2);
            header.Children.Add(playBtn);

            stack.Children.Add(header);

            if (group.IsExpanded || !string.IsNullOrEmpty(filter))
            {
                foreach (var item in matching)
                {
                    var isSelected = ReferenceEquals(item, _selectedRequest);
                    var itemBtn = new Button
                    {
                        Background = isSelected ? GetBrush("BgSelected") : Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(6, 4),
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Stretch
                    };

                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions("40,*,Auto") };
                    var mLbl = new TextBlock
                    {
                        Text = item.Method,
                        FontSize = 10.5,
                        FontWeight = FontWeight.Bold,
                        Foreground = GetMethodBrush(item.Method),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    var nLbl = new TextBlock
                    {
                        Text = item.Name,
                        FontSize = 12,
                        Foreground = GetBrush("TextPrimary"),
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(mLbl, 0);
                    Grid.SetColumn(nLbl, 1);
                    row.Children.Add(mLbl);
                    row.Children.Add(nLbl);

                    if (!string.IsNullOrEmpty(item.LastStatusBadge))
                    {
                        var badge = new TextBlock
                        {
                            Text = item.LastStatusBadge,
                            FontSize = 11,
                            FontWeight = FontWeight.Bold,
                            Foreground = item.LastPassed == true ? GetBrush("Status2xx") : GetBrush("Status5xx"),
                            Margin = new Thickness(6, 0, 0, 0),
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        Grid.SetColumn(badge, 2);
                        row.Children.Add(badge);
                    }

                    itemBtn.Content = row;
                    var capturedItem = item;
                    itemBtn.Click += (_, _) =>
                    {
                        SelectRequest(capturedGroup, capturedItem);
                        RebuildGroupsSidebar();
                    };

                    stack.Children.Add(itemBtn);
                }
            }

            card.Child = stack;
            GroupsContainer.Children.Add(card);
        }
    }

    // ==================== REQUEST EDITOR ====================

    private void SelectRequest(TestGroup group, ApiRequestItem item)
    {
        _selectedGroup = group;
        _selectedRequest = item;

        _suppressEditorEvents = true;
        _suppressUrlSync = true;
        try
        {
            RequestNameBox.Text = item.Name;
            RoleCombo.SelectedIndex = item.AutoAuthRole switch
            {
                "None" => 0,
                "Uye" => 1,
                "Gorevli" => 2,
                "Yonetici" => 3,
                _ => 4
            };
            ExpectedStatusBox.Text = item.ExpectedStatus?.ToString() ?? string.Empty;
            MethodCombo.SelectedIndex = item.Method.ToUpperInvariant() switch
            {
                "POST" => 1,
                "PUT" => 2,
                _ => 0
            };
            UrlBox.Text = item.Url;
            BodyBox.Text = item.BodyJson;
            BearerTokenBox.Text = item.BearerToken;
        }
        finally
        {
            _suppressEditorEvents = false;
            _suppressUrlSync = false;
        }

        RebuildParamsFromUrl();
        RebuildHeadersPanel();
    }

    private void OnRequestFieldChanged(object? sender, RoutedEventArgs e)
    {
        if (_suppressEditorEvents || _selectedRequest is null) return;

        _selectedRequest.Name = RequestNameBox.Text?.Trim() ?? _selectedRequest.Name;
        _selectedRequest.AutoAuthRole = RoleCombo.SelectedIndex switch
        {
            0 => "None",
            1 => "Uye",
            2 => "Gorevli",
            3 => "Yonetici",
            _ => "Manual"
        };
        _selectedRequest.ExpectedStatus = int.TryParse(ExpectedStatusBox.Text?.Trim(), out var code) ? code : null;
        _selectedRequest.Method = MethodCombo.SelectedIndex switch
        {
            1 => "POST",
            2 => "PUT",
            _ => "GET"
        };
        _selectedRequest.BodyJson = BodyBox.Text ?? string.Empty;
        _selectedRequest.BearerToken = BearerTokenBox.Text ?? string.Empty;
        _storage.Save(_groups);
    }

    private void OnUrlBoxTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_suppressEditorEvents || _selectedRequest is null) return;
        _selectedRequest.Url = UrlBox.Text ?? string.Empty;
        _storage.Save(_groups);
        if (!_suppressUrlSync)
            RebuildParamsFromUrl();
    }

    // ==================== PARAMS ====================

    private readonly List<KeyValueRow> _currentParams = [];

    private void RebuildParamsFromUrl()
    {
        _currentParams.Clear();
        var url = UrlBox.Text ?? string.Empty;
        var qIdx = url.IndexOf('?');
        if (qIdx >= 0 && qIdx + 1 < url.Length)
        {
            foreach (var part in url[(qIdx + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = part.IndexOf('=');
                if (eq >= 0)
                    _currentParams.Add(new KeyValueRow(Uri.UnescapeDataString(part[..eq]), Uri.UnescapeDataString(part[(eq + 1)..])));
                else
                    _currentParams.Add(new KeyValueRow(Uri.UnescapeDataString(part), string.Empty));
            }
        }
        RenderParamsPanel();
    }

    private void RenderParamsPanel()
    {
        ParamsRowsPanel.Children.Clear();
        foreach (var row in _currentParams.ToList())
        {
            ParamsRowsPanel.Children.Add(CreateKeyValueRowControl(
                row,
                onChanged: SyncUrlFromParams,
                onDelete: () =>
                {
                    _currentParams.Remove(row);
                    SyncUrlFromParams();
                    RenderParamsPanel();
                }));
        }
    }

    private void SyncUrlFromParams()
    {
        if (_selectedRequest is null) return;
        var current = UrlBox.Text ?? string.Empty;
        var qIdx = current.IndexOf('?');
        var basePart = qIdx >= 0 ? current[..qIdx] : current;

        var active = _currentParams
            .Where(p => p.Enabled && !string.IsNullOrWhiteSpace(p.Name))
            .Select(p => $"{Uri.EscapeDataString(p.Name.Trim())}={Uri.EscapeDataString(p.Value)}")
            .ToList();

        var updated = active.Count == 0 ? basePart : $"{basePart}?{string.Join("&", active)}";
        _suppressUrlSync = true;
        try
        {
            UrlBox.Text = updated;
            _selectedRequest.Url = updated;
            _storage.Save(_groups);
        }
        finally
        {
            _suppressUrlSync = false;
        }
    }

    private void OnAddParamClick(object? sender, RoutedEventArgs e)
    {
        _currentParams.Add(new KeyValueRow("q", ""));
        RenderParamsPanel();
    }

    // ==================== HEADERS & VARS ====================

    private void RebuildHeadersPanel()
    {
        HeadersRowsPanel.Children.Clear();
        if (_selectedRequest is null) return;

        foreach (var row in _selectedRequest.Headers.ToList())
        {
            HeadersRowsPanel.Children.Add(CreateKeyValueRowControl(
                row,
                onChanged: () => _storage.Save(_groups),
                onDelete: () =>
                {
                    _selectedRequest.Headers.Remove(row);
                    _storage.Save(_groups);
                    RebuildHeadersPanel();
                }));
        }
    }

    private void OnAddHeaderClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedRequest is null) return;
        _selectedRequest.Headers.Add(new KeyValueRow("X-Header", ""));
        _storage.Save(_groups);
        RebuildHeadersPanel();
    }

    private void OnAddIdempotencyHeaderClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedRequest is null) return;
        _selectedRequest.Headers.Add(new KeyValueRow("Idempotency-Key", "idem-{{uuid}}"));
        _storage.Save(_groups);
        RebuildHeadersPanel();
    }

    private void RebuildVarsPanel()
    {
        VarsRowsPanel.Children.Clear();
        foreach (var kv in _variables.ToList())
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("140,*,Auto"), Margin = new Thickness(0, 1) };
            var keyBox = new TextBox { Classes = { "code" }, Text = kv.Key, Margin = new Thickness(0, 0, 5, 0) };
            var valBox = new TextBox { Classes = { "code" }, Text = kv.Value, Margin = new Thickness(0, 0, 5, 0) };
            var delBtn = new Button { Classes = { "subtle" }, Content = "×", Padding = new Thickness(7, 3) };

            var currentKey = kv.Key;
            valBox.TextChanged += (_, _) => _variables[currentKey] = valBox.Text ?? string.Empty;
            keyBox.LostFocus += (_, _) =>
            {
                var newKey = keyBox.Text?.Trim() ?? string.Empty;
                if (!string.IsNullOrEmpty(newKey) && newKey != currentKey)
                {
                    var v = _variables.GetValueOrDefault(currentKey, "");
                    _variables.Remove(currentKey);
                    _variables[newKey] = v;
                    currentKey = newKey;
                }
            };
            delBtn.Click += (_, _) => { _variables.Remove(currentKey); RebuildVarsPanel(); };

            Grid.SetColumn(keyBox, 0);
            Grid.SetColumn(valBox, 1);
            Grid.SetColumn(delBtn, 2);
            grid.Children.Add(keyBox);
            grid.Children.Add(valBox);
            grid.Children.Add(delBtn);
            VarsRowsPanel.Children.Add(grid);
        }
    }

    private void OnAddVarClick(object? sender, RoutedEventArgs e)
    {
        _variables[$"var{_variables.Count + 1}"] = "";
        RebuildVarsPanel();
    }

    private Control CreateKeyValueRowControl(KeyValueRow row, Action onChanged, Action onDelete)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,140,*,Auto") };
        var chk = new CheckBox { IsChecked = row.Enabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        var nameBox = new TextBox { Classes = { "code" }, Text = row.Name, Watermark = "Ad", Margin = new Thickness(0, 0, 5, 0) };
        var valBox = new TextBox { Classes = { "code" }, Text = row.Value, Watermark = "Değer", Margin = new Thickness(0, 0, 5, 0) };
        var delBtn = new Button { Classes = { "subtle" }, Content = "×", Padding = new Thickness(7, 3) };

        chk.IsCheckedChanged += (_, _) => { row.Enabled = chk.IsChecked == true; onChanged(); };
        nameBox.TextChanged += (_, _) => { row.Name = nameBox.Text ?? string.Empty; onChanged(); };
        valBox.TextChanged += (_, _) => { row.Value = valBox.Text ?? string.Empty; onChanged(); };
        delBtn.Click += (_, _) => onDelete();

        Grid.SetColumn(chk, 0);
        Grid.SetColumn(nameBox, 1);
        Grid.SetColumn(valBox, 2);
        Grid.SetColumn(delBtn, 3);
        grid.Children.Add(chk);
        grid.Children.Add(nameBox);
        grid.Children.Add(valBox);
        grid.Children.Add(delBtn);
        return grid;
    }

    // ==================== BODY / TOKEN HELPERS ====================

    private void OnFormatBodyClick(object? sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(BodyBox.Text))
            BodyBox.Text = RequestRunnerService.FormatJsonOrRaw(BodyBox.Text);
    }

    private void InsertIntoBody(string snippet)
    {
        var caret = BodyBox.CaretIndex;
        var current = BodyBox.Text ?? string.Empty;
        BodyBox.Text = current.Insert(Math.Clamp(caret, 0, current.Length), snippet);
        BodyBox.CaretIndex = Math.Min(BodyBox.Text.Length, caret + snippet.Length);
    }

    private void OnInsertUuidClick(object? sender, RoutedEventArgs e) => InsertIntoBody("{{uuid}}");
    private void OnInsertLastLoanClick(object? sender, RoutedEventArgs e) => InsertIntoBody("{{lastLoanId}}");
    private void OnInsertLastBookClick(object? sender, RoutedEventArgs e) => InsertIntoBody("{{lastBookId}}");

    private void OnUseCapturedTokenClick(object? sender, RoutedEventArgs e)
    {
        RoleCombo.SelectedIndex = 4; // Manual
        BearerTokenBox.Text = "{{accessToken}}";
    }

    private void OnCorruptTokenClick(object? sender, RoutedEventArgs e)
    {
        RoleCombo.SelectedIndex = 4; // Manual
        BearerTokenBox.Text = "bozuk-token-401-test";
    }

    // ==================== EXECUTION ====================

    private async Task<bool> PrepareDatabaseAsync(DiscoveredServer server)
    {
        if (!string.Equals(ActiveServerKey, server.BaseUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
        {
            FooterStatusText.Text = _loc.T("TargetMismatch");
            return false;
        }

        var (ok, message) = await _runner.ResetTestingDatabaseAsync(server.BaseUrl);
        if (!ok)
        {
            ClearResponseDisplay();
            FooterStatusText.Text = _loc.F("ResetFailed", message);
        }
        return ok;
    }

    private async void OnSendClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedRequest is null || IsBusy) return;
        IsBusy = true;
        try
        {
            // Independent single test: if AutoResetDb is checked and this group is NOT a chained scenario, reset DB before running!
            if (AutoResetDbCheck.IsChecked == true &&
                _activeServer?.SupportsReset == true &&
                _selectedGroup is { IsScenario: false })
            {
                if (!await PrepareDatabaseAsync(_activeServer)) return;
            }

            FooterStatusText.Text = $"{_selectedRequest.Method} {_selectedRequest.Url}...";
            var result = await _runner.ExecuteAsync(_selectedRequest, _variables, IsSdkMode);
            RecordAndRenderResult(result);
            RebuildGroupsSidebar();
            RebuildVarsPanel();
            FooterStatusText.Text = $"{(result.Passed ? "PASS" : "FAIL")} · {result.StatusText} ({result.DurationMs} ms)";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RunGroupAsync(TestGroup group)
    {
        if (IsBusy || group.Items.Count == 0) return;
        IsBusy = true;
        group.IsExpanded = true;

        var passCount = 0;
        try
        {
            group.ClearRuntimeState();
            RebuildGroupsSidebar();
            // For scenarios: reset DB ONCE at the beginning so steps chain cleanly.
            if (AutoResetDbCheck.IsChecked == true &&
                _activeServer?.SupportsReset == true &&
                group.IsScenario &&
                group.ResetDbBeforeRun)
            {
                FooterStatusText.Text = "Senaryo öncesi veritabanı sıfırlanıyor...";
                if (!await PrepareDatabaseAsync(_activeServer)) return;
            }

            for (var i = 0; i < group.Items.Count; i++)
            {
                var item = group.Items[i];

                // For independent test groups: reset DB before EACH individual test so every test is isolated!
                if (AutoResetDbCheck.IsChecked == true &&
                    _activeServer?.SupportsReset == true &&
                    !group.IsScenario &&
                    group.ResetDbBeforeRun)
                {
                    if (!await PrepareDatabaseAsync(_activeServer)) return;
                }

                SelectRequest(group, item);
                FooterStatusText.Text = $"({i + 1}/{group.Items.Count}) {item.Name}...";
                var res = await _runner.ExecuteAsync(item, _variables, IsSdkMode);
                RecordAndRenderResult(res);
                if (res.Passed) passCount++;
                RebuildGroupsSidebar();
                RebuildVarsPanel();
            }

            group.RunSummary = $"{passCount}/{group.Items.Count}";
            group.LastAllPassed = passCount == group.Items.Count;
            RebuildGroupsSidebar();
            FooterStatusText.Text = $"{group.Name}: {passCount}/{group.Items.Count} geçti.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RecordAndRenderResult(ExecutionResult res)
    {
        _lastResult = res;
        var list = GetHistory(res.ServerBaseUrl);
        list.Insert(0, res);
        if (list.Count > 100) list.RemoveAt(list.Count - 1);

        RenderExecutionResult(res);
        RebuildHistoryPanel();
    }

    private void RenderExecutionResult(ExecutionResult res)
    {
        StatusPillText.Text = res.StatusText;
        StatusPillText.Foreground = GetStatusBrush(res.StatusCode);

        VerdictBadgeBorder.IsVisible = true;
        VerdictBadgeBorder.Background = GetBrush(res.Passed ? "EnvTestBg" : "EnvProdBg");
        VerdictBadgeText.Foreground = GetBrush(res.Passed ? "EnvTestFg" : "EnvProdFg");
        VerdictBadgeText.Text = res.Passed
            ? $"{_loc.T("VerdictPass")} ({res.ExpectedStatus?.ToString() ?? "2xx"})"
            : $"{_loc.T("VerdictFail")} ({_loc.T("ExpectedShort")} {res.ExpectedStatus?.ToString() ?? "2xx"})";

        ReplayBadge.IsVisible = res.IsReplay;
        DurationText.Text = $"{res.DurationMs} ms";
        SizeText.Text = FormatBytes(res.SizeBytes);

        ResponseBodyBox.Text = res.NumberedBody;

        ResponseHeadersTab.Header = $"{_loc.T("TabRespHeaders")} ({res.Headers.Count})";
        ResponseHeadersPanel.Children.Clear();
        foreach (var h in res.Headers)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("190,*") };
            var k = new TextBlock { Text = h.Name, FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"), FontSize = 12, Foreground = GetBrush("AccentText") };
            var v = new TextBlock { Text = h.Value, FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"), FontSize = 12, Foreground = GetBrush("TextPrimary"), TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(k, 0);
            Grid.SetColumn(v, 1);
            g.Children.Add(k);
            g.Children.Add(v);
            ResponseHeadersPanel.Children.Add(g);
        }
    }

    private void RebuildHistoryPanel()
    {
        var list = GetHistory(ActiveServerKey);
        HistoryTab.Header = $"{_loc.T("TabHistory")} ({list.Count})";
        HistoryPanel.Children.Clear();

        foreach (var entry in list)
        {
            var btn = new Button
            {
                Background = GetBrush("BgInput"),
                BorderBrush = GetBrush("BorderSubtle"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 5),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };

            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("54,42,52,*,Auto") };
            var time = new TextBlock { Text = entry.ExecutedAt.ToString("HH:mm:ss"), FontSize = 11, Foreground = GetBrush("TextMuted"), VerticalAlignment = VerticalAlignment.Center };
            var method = new TextBlock { Text = entry.Method, FontSize = 11, FontWeight = FontWeight.Bold, Foreground = GetMethodBrush(entry.Method), VerticalAlignment = VerticalAlignment.Center };
            var status = new TextBlock
            {
                Text = entry.StatusCode == 0 ? "ERR" : $"{entry.StatusCode} {(entry.Passed ? "✓" : "✗")}",
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                Foreground = entry.Passed ? GetBrush("Status2xx") : GetBrush("Status5xx"),
                VerticalAlignment = VerticalAlignment.Center
            };
            var url = new TextBlock { Text = entry.RequestName, FontSize = 11.5, Foreground = GetBrush("TextPrimary"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var ms = new TextBlock { Text = $"{entry.DurationMs} ms", FontSize = 11, Foreground = GetBrush("TextSecondary"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };

            Grid.SetColumn(time, 0);
            Grid.SetColumn(method, 1);
            Grid.SetColumn(status, 2);
            Grid.SetColumn(url, 3);
            Grid.SetColumn(ms, 4);
            g.Children.Add(time);
            g.Children.Add(method);
            g.Children.Add(status);
            g.Children.Add(url);
            g.Children.Add(ms);

            btn.Content = g;
            var captured = entry;
            btn.Click += (_, _) =>
            {
                RenderExecutionResult(captured);
                ResponseTabs.SelectedIndex = 0;
            };
            HistoryPanel.Children.Add(btn);
        }
    }

    private void OnClearHistoryClick(object? sender, RoutedEventArgs e)
    {
        GetHistory(ActiveServerKey).Clear();
        RebuildHistoryPanel();
    }

    private async void OnCopyResponseClick(object? sender, RoutedEventArgs e)
    {
        if (_lastResult is null || Clipboard is null) return;
        await Clipboard.SetTextAsync(_lastResult.FormattedBody);
        FooterStatusText.Text = "Kopyalandı.";
    }

    // ==================== BRUSH HELPERS ====================

    private IBrush GetBrush(string key) =>
        Application.Current?.TryGetResource(key, ActualThemeVariant, out var res) == true && res is IBrush b
            ? b
            : Brushes.Gray;

    private IBrush GetMethodBrush(string method) => method.ToUpperInvariant() switch
    {
        "GET" => GetBrush("MethodGet"),
        "POST" => GetBrush("MethodPost"),
        "PUT" => GetBrush("MethodPut"),
        _ => GetBrush("TextPrimary")
    };

    private IBrush GetStatusBrush(int status) => status switch
    {
        >= 200 and < 300 => GetBrush("Status2xx"),
        >= 400 and < 500 => GetBrush("Status4xx"),
        >= 500 or 0 => GetBrush("Status5xx"),
        _ => GetBrush("TextSecondary")
    };

    private static string FormatBytes(int bytes) =>
        bytes < 1024 ? $"{bytes} B" : $"{bytes / 1024.0:F2} KB";
}
