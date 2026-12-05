// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace RafDefteri.TestGui.Models;

public abstract class ObservableModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? prop = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
        return true;
    }

    protected void Raise([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public sealed class KeyValueRow : ObservableModel
{
    private bool _enabled = true;
    private string _name = string.Empty;
    private string _value = string.Empty;

    public bool Enabled { get => _enabled; set => SetField(ref _enabled, value); }
    public string Name { get => _name; set => SetField(ref _name, value); }
    public string Value { get => _value; set => SetField(ref _value, value); }

    public KeyValueRow() { }

    public KeyValueRow(string name, string value, bool enabled = true)
    {
        _name = name;
        _value = value;
        _enabled = enabled;
    }
}

public sealed class ApiRequestItem : ObservableModel
{
    private string _name = "Yeni İstek";
    private string _method = "GET";
    private string _url = "{{baseUrl}}/api/v1/health";
    private string _bodyJson = string.Empty;
    private string _autoAuthRole = "Manual"; // "None" | "Uye" | "Gorevli" | "Yonetici" | "Manual"
    private string _bearerToken = "{{accessToken}}";
    private int? _expectedStatus = 200;

    private int? _lastStatusCode;
    private bool? _lastPassed;
    private string _lastStatusBadge = string.Empty;
    private long? _lastDurationMs;

    public string Name { get => _name; set => SetField(ref _name, value); }
    public string Method { get => _method; set => SetField(ref _method, value); }
    public string Url { get => _url; set => SetField(ref _url, value); }
    public string BodyJson { get => _bodyJson; set => SetField(ref _bodyJson, value); }
    public string AutoAuthRole { get => _autoAuthRole; set => SetField(ref _autoAuthRole, value); }
    public string BearerToken { get => _bearerToken; set => SetField(ref _bearerToken, value); }
    public int? ExpectedStatus { get => _expectedStatus; set => SetField(ref _expectedStatus, value); }

    [JsonIgnore] public int? LastStatusCode { get => _lastStatusCode; set => SetField(ref _lastStatusCode, value); }
    [JsonIgnore] public bool? LastPassed { get => _lastPassed; set => SetField(ref _lastPassed, value); }
    [JsonIgnore] public string LastStatusBadge { get => _lastStatusBadge; set => SetField(ref _lastStatusBadge, value); }
    [JsonIgnore] public long? LastDurationMs { get => _lastDurationMs; set => SetField(ref _lastDurationMs, value); }

    public ObservableCollection<KeyValueRow> Headers { get; set; } = new();

    public void ClearRuntimeState()
    {
        LastStatusCode = null;
        LastPassed = null;
        LastStatusBadge = string.Empty;
        LastDurationMs = null;
    }
}

public sealed class TestGroup : ObservableModel
{
    private string _name = string.Empty;
    private bool _isScenario;
    private bool _resetDbBeforeRun;
    private bool _isExpanded = true;
    private string _runSummary = string.Empty;
    private bool? _lastAllPassed;

    public string Name { get => _name; set => SetField(ref _name, value); }
    public bool IsScenario { get => _isScenario; set => SetField(ref _isScenario, value); }
    public bool ResetDbBeforeRun { get => _resetDbBeforeRun; set => SetField(ref _resetDbBeforeRun, value); }
    public bool IsExpanded { get => _isExpanded; set => SetField(ref _isExpanded, value); }

    [JsonIgnore] public string RunSummary { get => _runSummary; set => SetField(ref _runSummary, value); }
    [JsonIgnore] public bool? LastAllPassed { get => _lastAllPassed; set => SetField(ref _lastAllPassed, value); }

    public ObservableCollection<ApiRequestItem> Items { get; set; } = new();

    public void ClearRuntimeState()
    {
        RunSummary = string.Empty;
        LastAllPassed = null;
        foreach (var item in Items)
            item.ClearRuntimeState();
    }
}

public sealed record ResponseHeaderRow(string Name, string Value);

public sealed record ExecutionResult(
    DateTimeOffset ExecutedAt,
    string ServerBaseUrl,
    string RequestName,
    string Method,
    string ResolvedUrl,
    string Mode,
    string UsedRole,
    int StatusCode,
    string StatusText,
    int? ExpectedStatus,
    bool Passed,
    long DurationMs,
    int SizeBytes,
    bool IsReplay,
    string FormattedBody,
    string NumberedBody,
    IReadOnlyList<ResponseHeaderRow> Headers,
    IReadOnlyList<string> CapturedVars,
    string? ErrorMessage = null);

public sealed record DiscoveredServer(
    string BaseUrl,
    int Port,
    string Instance,
    string Environment,
    string ApiVersion,
    bool IsManagedSandbox)
{
    public bool IsProduction => string.Equals(Environment, "Production", StringComparison.OrdinalIgnoreCase);
    public bool SupportsReset => string.Equals(Environment, "Testing", StringComparison.OrdinalIgnoreCase);
    public string BadgeText => IsProduction ? "ÜRETİM" : (IsManagedSandbox ? "TEST SANDBOX" : $"TEST ({Environment})");
    public string DisplayLabel => $":{Port}  [{Instance}]  ({Environment})";
}
