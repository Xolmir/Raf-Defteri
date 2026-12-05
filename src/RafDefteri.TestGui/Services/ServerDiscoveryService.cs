// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Net;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Text.Json;
using RafDefteri.Contracts;
using RafDefteri.TestGui.Models;

namespace RafDefteri.TestGui.Services;

public sealed class ServerDiscoveryService
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<DiscoveredServer>> ScanLocalRafDefteriServersAsync(string? managedBaseUrl, CancellationToken ct = default)
    {
        var candidatePorts = new HashSet<int> { 5000, 5001, 5050, 5100, 5200 };

        try
        {
            var listeners = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners();
            foreach (var ep in listeners)
            {
                if (ep.Port is >= 1024 and <= 65535 &&
                    (IPAddress.IsLoopback(ep.Address) || ep.Address.Equals(IPAddress.Any) || ep.Address.Equals(IPAddress.IPv6Any)))
                {
                    candidatePorts.Add(ep.Port);
                }
            }
        }
        catch
        {
            // Fallback to default candidate ports.
        }

        if (!string.IsNullOrWhiteSpace(managedBaseUrl) && Uri.TryCreate(managedBaseUrl, UriKind.Absolute, out var mUri))
            candidatePorts.Add(mUri.Port);

        using var http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(450) };
        var tasks = candidatePorts.OrderBy(p => p).Select(port => ProbePortAsync(http, port, managedBaseUrl, ct));
        var results = await Task.WhenAll(tasks);

        return results.Where(r => r is not null).Cast<DiscoveredServer>().OrderByDescending(s => s.IsManagedSandbox).ThenBy(s => s.Port).ToList();
    }

    public async Task<DiscoveredServer?> ProbeUrlAsync(string baseUrl, bool isManaged, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(baseUrl.TrimEnd('/'), UriKind.Absolute, out var uri))
            return null;

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        try
        {
            using var resp = await http.GetAsync($"{uri.ToString().TrimEnd('/')}/api/v1/health", ct);
            if (!resp.IsSuccessStatusCode)
                return null;
            var health = await resp.Content.ReadFromJsonAsync<HealthDto>(JsonOpts, ct);
            if (health is null ||
                !string.Equals(health.Status, "ok", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(health.Environment, "Testing", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return new DiscoveredServer(
                uri.ToString().TrimEnd('/'),
                uri.Port,
                health.Instance,
                health.Environment,
                health.ApiVersion,
                isManaged);
        }
        catch
        {
            return null;
        }
    }

    private static async Task<DiscoveredServer?> ProbePortAsync(HttpClient http, int port, string? managedBaseUrl, CancellationToken ct)
    {
        var baseUrl = $"http://127.0.0.1:{port}";
        try
        {
            using var resp = await http.GetAsync($"{baseUrl}/api/v1/health", ct);
            if (!resp.IsSuccessStatusCode)
                return null;

            var health = await resp.Content.ReadFromJsonAsync<HealthDto>(JsonOpts, ct);
            if (health is null ||
                !string.Equals(health.Status, "ok", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(health.Environment, "Testing", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var isManaged = !string.IsNullOrWhiteSpace(managedBaseUrl) &&
                            string.Equals(managedBaseUrl.TrimEnd('/'), baseUrl, StringComparison.OrdinalIgnoreCase);

            return new DiscoveredServer(baseUrl, port, health.Instance, health.Environment, health.ApiVersion, isManaged);
        }
        catch
        {
            return null;
        }
    }
}
