// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using RafDefteri.Server.Infrastructure;

namespace RafDefteri.Server.Data;

public sealed class SqliteDb
{
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly CompareInfo TrCompare = TrCulture.CompareInfo;
    private readonly ResolvedStoragePaths _paths;

    public SqliteDb(ResolvedStoragePaths paths)
    {
        _paths = paths;
    }

    public ResolvedStoragePaths Paths => _paths;

    public static string NormalizeTurkish(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;
        var text = input.Trim().ToLower(TrCulture).Normalize(NormalizationForm.FormD);
        var normalized = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.NonSpacingMark) continue;
            normalized.Append(rune.Value == 'ı' ? "i" : rune.ToString());
        }
        return normalized.ToString();
    }

    public async Task<SqliteConnection> OpenConnectionAsync(CancellationToken ct = default)
    {
        var conn = new SqliteConnection(_paths.ConnectionString);
        await conn.OpenAsync(ct);

        conn.CreateCollation("TR_CI", static (x, y) => TrCompare.Compare(x, y, CompareOptions.IgnoreCase));
        conn.CreateFunction<string?, string>("tr_norm", NormalizeTurkish);

        await using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON; PRAGMA journal_mode = WAL; PRAGMA busy_timeout = 5000;";
        await pragma.ExecuteNonQueryAsync(ct);

        return conn;
    }

    public async Task<T> ExecuteReadAsync<T>(Func<SqliteConnection, Task<T>> action, CancellationToken ct = default)
    {
        await using var conn = await OpenConnectionAsync(ct);
        try
        {
            return await action(conn);
        }
        catch (SqliteException ex)
        {
            throw ProblemDetailsHelper.TranslateSqliteException(ex);
        }
    }

    public async Task<T> ExecuteWriteAsync<T>(Func<SqliteConnection, SqliteTransaction, Task<T>> action, CancellationToken ct = default)
    {
        const int maxAttempts = 4;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            await using var conn = await OpenConnectionAsync(ct);
            SqliteTransaction? tx = null;
            try
            {
                await using (var beginCmd = conn.CreateCommand())
                {
                    beginCmd.CommandText = "BEGIN IMMEDIATE;";
                    await beginCmd.ExecuteNonQueryAsync(ct);
                }

                // We manage BEGIN IMMEDIATE / COMMIT / ROLLBACK explicitly to guarantee write-lock acquisition upfront.
                var result = await action(conn, tx!);

                await using (var commitCmd = conn.CreateCommand())
                {
                    commitCmd.CommandText = "COMMIT;";
                    await commitCmd.ExecuteNonQueryAsync(ct);
                }

                return result;
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode is 5 or 6) // SQLITE_BUSY / SQLITE_LOCKED
            {
                await TryRollbackAsync(conn);
                if (attempt == maxAttempts)
                    throw ApiException.DatabaseBusy();
                var delayMs = 75 * attempt + Random.Shared.Next(15, 60);
                await Task.Delay(delayMs, ct);
            }
            catch (SqliteException ex)
            {
                await TryRollbackAsync(conn);
                throw ProblemDetailsHelper.TranslateSqliteException(ex);
            }
            catch
            {
                await TryRollbackAsync(conn);
                throw;
            }
        }

        throw ApiException.DatabaseBusy();
    }

    public async Task ExecuteWriteAsync(Func<SqliteConnection, SqliteTransaction, Task> action, CancellationToken ct = default)
    {
        await ExecuteWriteAsync(async (conn, tx) =>
        {
            await action(conn, tx);
            return true;
        }, ct);
    }

    public async Task<(string FileName, long SizeBytes, long CreatedAtUnix)> CreateOnlineBackupAsync(long nowUnix, CancellationToken ct = default)
    {
        Directory.CreateDirectory(_paths.BackupsDir);
        var fileName = $"kutuphane-{DateTimeOffset.FromUnixTimeSeconds(nowUnix):yyyyMMdd-HHmmss}-{Random.Shared.Next(1000, 9999)}.db";
        var destPath = Path.Combine(_paths.BackupsDir, fileName);

        await using var source = await OpenConnectionAsync(ct);
        await using var destination = new SqliteConnection($"Data Source={destPath};Pooling=False");
        await destination.OpenAsync(ct);
        source.BackupDatabase(destination);

        var size = new FileInfo(destPath).Length;
        return (fileName, size, nowUnix);
    }

    public IReadOnlyList<(string FileName, long SizeBytes, long CreatedAtUnix)> ListBackups()
    {
        if (!Directory.Exists(_paths.BackupsDir))
            return [];

        return new DirectoryInfo(_paths.BackupsDir)
            .GetFiles("*.db", SearchOption.TopDirectoryOnly)
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Select(f => (f.Name, f.Length, new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero).ToUnixTimeSeconds()))
            .ToList();
    }

    public string ResolveBackupFilePath(string fileName)
    {
        var clean = fileName?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(clean) ||
            clean != Path.GetFileName(clean) ||
            !clean.EndsWith(".db", StringComparison.OrdinalIgnoreCase) ||
            clean.Contains("..", StringComparison.Ordinal))
        {
            throw ApiException.ValidationField("fileName", "Geçersiz yedek dosya adı.");
        }

        var fullBackupsDir = Path.GetFullPath(_paths.BackupsDir);
        var fullPath = Path.GetFullPath(Path.Combine(fullBackupsDir, clean));
        if (!fullPath.StartsWith(fullBackupsDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(fullPath, Path.Combine(fullBackupsDir, clean), StringComparison.OrdinalIgnoreCase))
        {
            throw ApiException.ValidationField("fileName", "Geçersiz yedek yolu.");
        }

        if (!File.Exists(fullPath))
            throw ApiException.NotFound($"Yedek dosyası bulunamadı: {clean}");

        return fullPath;
    }

    public async Task<(string RestoredFileName, string SafetyBackupFileName, long RestoredAtUnix)> RestoreFromBackupAsync(
        string fileName, long nowUnix, CancellationToken ct = default)
    {
        var sourcePath = ResolveBackupFilePath(fileName);

        // Validate that the backup file is a valid Raf Defteri SQLite database before overwriting anything.
        await using (var verify = new SqliteConnection($"Data Source={sourcePath};Mode=ReadOnly;Pooling=False"))
        {
            await verify.OpenAsync(ct);
            await using var check = verify.CreateSql(
                "SELECT COUNT(1) FROM sqlite_master WHERE type='table' AND name IN ('Kitap', 'AspNetUsers');");
            var count = Convert.ToInt32(await check.ExecuteScalarAsync(ct));
            if (count < 2)
                throw ApiException.Validation("Seçilen dosya geçerli bir Raf Defteri yedeği değil.");

            // Legacy backups may lack Ozet, but an incompatible column must not replace the live one.
            await using var schema = verify.CreateSql("""
                SELECT COUNT(*) = 8 AND NOT EXISTS (
                    SELECT 1 FROM pragma_table_info('Kitap')
                    WHERE name = 'Ozet' COLLATE NOCASE AND (upper(type) <> 'TEXT' OR "notnull" <> 0)
                )
                FROM pragma_table_info('Kitap')
                WHERE name COLLATE NOCASE IN ('Kitap_Id', 'Baslik', 'Isbn', 'Baski', 'Yayin_Yili', 'Baski_Yili', 'Konu', 'Aktif');
                """);
            if (Convert.ToInt32(await schema.ExecuteScalarAsync(ct)) != 1)
                throw ApiException.Validation("Yedekteki kitap tablosu uyumlu değil.");
        }

        // Take an automatic safety snapshot before restoring.
        Directory.CreateDirectory(_paths.BackupsDir);
        var safetyName = $"pre-restore-{DateTimeOffset.FromUnixTimeSeconds(nowUnix):yyyyMMdd-HHmmss}-{Random.Shared.Next(1000, 9999)}.db";
        var safetyPath = Path.Combine(_paths.BackupsDir, safetyName);
        await using (var current = await OpenConnectionAsync(ct))
        await using (var safetyDest = new SqliteConnection($"Data Source={safetyPath};Pooling=False"))
        {
            await safetyDest.OpenAsync(ct);
            current.BackupDatabase(safetyDest);
        }

        // Restore using SQLite online backup API in reverse (backup -> live).
        SqliteConnection.ClearAllPools();
        await using (var backupSrc = new SqliteConnection($"Data Source={sourcePath};Mode=ReadOnly;Pooling=False"))
        await using (var liveDest = new SqliteConnection($"Data Source={_paths.DatabasePath};Pooling=False"))
        {
            await backupSrc.OpenAsync(ct);
            await liveDest.OpenAsync(ct);
            backupSrc.BackupDatabase(liveDest);
            await DatabaseBootstrapper.EnsureBookSummaryColumnAsync(liveDest);
            await using var cp = liveDest.CreateSql("PRAGMA wal_checkpoint(TRUNCATE);");
            await cp.ExecuteNonQueryAsync(ct);
        }
        SqliteConnection.ClearAllPools();

        return (Path.GetFileName(sourcePath), safetyName, nowUnix);
    }

    public void TryCheckpointOnShutdown()
    {
        try
        {
            using var conn = new SqliteConnection(_paths.ConnectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            cmd.ExecuteNonQuery();
        }
        catch
        {
            // Best effort on shutdown.
        }
    }

    private static async Task TryRollbackAsync(SqliteConnection conn)
    {
        try
        {
            await using var rb = conn.CreateCommand();
            rb.CommandText = "ROLLBACK;";
            await rb.ExecuteNonQueryAsync();
        }
        catch
        {
            // Transaction may already be inactive.
        }
    }
}

public static class SqliteCommandExtensions
{
    public static SqliteCommand CreateSql(this SqliteConnection conn, string sql)
    {
        var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return cmd;
    }

    public static SqliteCommand Param(this SqliteCommand cmd, string name, object? value)
    {
        cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    public static async Task<long> LastInsertRowIdAsync(this SqliteConnection conn)
    {
        await using var cmd = conn.CreateSql("SELECT last_insert_rowid();");
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }
}
