// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Text.Json;

namespace RafDefteri.TestGui.Services;

public sealed class IsolatedServerManager : IDisposable
{
    private Process? _process;
    private string? _tempDir;

    public bool IsRunning => _process is { HasExited: false };
    public string? BaseUrl { get; private set; }
    public string? DatabasePath { get; private set; }

    public async Task<(string BaseUrl, string DatabasePath)> StartIsolatedTestServerAsync(CancellationToken ct = default)
    {
        Stop();

        var tempDir = Path.Combine(Path.GetTempPath(), "RafDefteriTestGui", "sandbox-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        _tempDir = tempDir;

        var (fileName, args) = ResolveServerLaunchCommand(tempDir);

        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = args,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        var proc = Process.Start(psi) ?? throw new InvalidOperationException("İzole test sunucusu başlatılamadı.");
        _process = proc;

        var readyTcs = new TaskCompletionSource<(string BaseUrl, string DatabasePath)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stderrLines = new List<string>();

        proc.OutputDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            var line = e.Data.Trim();
            if (line.StartsWith("{") && line.Contains("\"status\":\"ready\""))
            {
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var url = doc.RootElement.GetProperty("baseUrl").GetString() ?? string.Empty;
                    var db = doc.RootElement.GetProperty("databasePath").GetString() ?? string.Empty;
                    readyTcs.TrySetResult((url, db));
                }
                catch
                {
                    // Ignore non-matching json line
                }
            }
        };

        proc.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                stderrLines.Add(e.Data);
        };

        proc.Exited += (_, _) =>
        {
            readyTcs.TrySetException(new InvalidOperationException(
                "İzole sunucu erken kapandı: " + string.Join(" | ", stderrLines.TakeLast(5))));
        };

        proc.EnableRaisingEvents = true;
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(25));
        using var reg = timeoutCts.Token.Register(() => readyTcs.TrySetException(
            new TimeoutException("İzole test sunucusu 25 saniye içinde hazır olmadı.")));

        var result = await readyTcs.Task;
        BaseUrl = result.BaseUrl.TrimEnd('/');
        DatabasePath = result.DatabasePath;
        return (BaseUrl, DatabasePath);
    }

    public void Stop()
    {
        try
        {
            if (_process is { HasExited: false })
            {
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit(3000);
            }
        }
        catch
        {
            // Ignore shutdown errors
        }
        finally
        {
            _process?.Dispose();
            _process = null;
            BaseUrl = null;
            DatabasePath = null;
        }

        if (!string.IsNullOrEmpty(_tempDir))
        {
            try
            {
                if (Directory.Exists(_tempDir))
                    Directory.Delete(_tempDir, recursive: true);
            }
            catch
            {
                // Best effort temp cleanup
            }
            _tempDir = null;
        }
    }

    private static (string FileName, string Args) ResolveServerLaunchCommand(string dataDir)
    {
        var serverFlags =
            $"--parent-pid {Environment.ProcessId} " +
            $"--Server:Host 127.0.0.1 " +
            $"--Server:Port 0 " +
            $"--Server:Environment Testing " +
            $"--Server:InstanceName gui-sandbox " +
            $"--Storage:DataDir \"{dataDir}\" " +
            $"--Circulation:AutoMarkLostEnabled false " +
            $"--Bootstrap:SeedDemoData true " +
            $"--Testing:AllowClockOverride true " +
            $"--print-startup-info";

        // 1. Look for compiled RafDefteri.Server.dll next to repo src/
        var solutionRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var dllCandidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "RafDefteri.Server.dll"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "server", "RafDefteri.Server.dll")),
            Path.Combine(solutionRoot, "src", "RafDefteri.Server", "bin", "Debug", "net10.0", "RafDefteri.Server.dll"),
            Path.Combine(solutionRoot, "src", "RafDefteri.Server", "bin", "Release", "net10.0", "RafDefteri.Server.dll")
        };

        foreach (var dll in dllCandidates)
        {
            if (File.Exists(dll))
                return ("dotnet", $"\"{dll}\" {serverFlags}");
        }

        // 2. Fallback: dotnet run --project
        var csproj = Path.Combine(solutionRoot, "src", "RafDefteri.Server", "RafDefteri.Server.csproj");
        if (File.Exists(csproj))
            return ("dotnet", $"run --no-build --project \"{csproj}\" -- {serverFlags}");

        throw new FileNotFoundException("RafDefteri.Server derlemesi bulunamadı. Önce çözümü derleyin.");
    }

    public void Dispose() => Stop();
}
