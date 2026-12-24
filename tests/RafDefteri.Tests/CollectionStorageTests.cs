// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using RafDefteri.TestGui.Services;
using Xunit;

namespace RafDefteri.Tests;

public sealed class CollectionStorageTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("raf-collections-");
    public void Dispose() => _dir.Delete(recursive: true);

    [Fact]
    public void CustomGroupSurvivesRestart()
    {
        var storage = new CollectionStorageService(() => [new()], _dir.FullName);
        storage.Save([new() { Name = "Özel grup" }]);
        var reloaded = new CollectionStorageService(() => [new()], _dir.FullName);
        Assert.Equal("Özel grup", Assert.Single(reloaded.LoadOrDefault()).Name);
        Assert.Null(reloaded.BackupPath);
        Assert.Null(reloaded.SaveError);
    }

    [Theory]
    [InlineData("[{")]
    [InlineData("[null]")]
    [InlineData("[{\"items\":null}]")]
    public void BrokenFileIsPreservedBeforeAutosave(string original)
    {
        var storage = new CollectionStorageService(() => [new()], _dir.FullName);
        File.WriteAllText(storage.FilePath, original);
        var groups = storage.LoadOrDefault();
        Assert.NotEmpty(groups);
        storage.Save(groups);
        Assert.NotNull(storage.BackupPath);
        Assert.Equal(original, File.ReadAllText(storage.BackupPath));
        Assert.Null(storage.SaveError);
    }

    [Fact]
    public void FailedWriteIsReportedAndCanBeRetried()
    {
        var storage = new CollectionStorageService(() => [new()], _dir.FullName);
        Directory.CreateDirectory(storage.FilePath);
        storage.Save([new()]);
        Assert.NotNull(storage.SaveError);
        Assert.Empty(_dir.GetFiles("*.tmp"));
        Directory.Delete(storage.FilePath);
        storage.Save([new()]);
        Assert.Null(storage.SaveError);
        Assert.True(File.Exists(storage.FilePath));
    }
}
