using RenderWatch.Core.History;
using RenderWatch.Core.Models;
using RenderWatch.Core.Settings;

namespace RenderWatch.Tests;

public sealed class PersistenceTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("PCWatch-tests-").FullName;

    [Fact]
    public async Task SettingsReadFailurePreservesSavedPreferences()
    {
        if (!OperatingSystem.IsWindows()) return;
        var path = Path.Combine(_directory, "settings.json");
        await new JsonSettingsManager(path).SaveSettingsAsync(new AppSettings
        {
            Appearance = "Graphite",
            PollingIntervalIdleSec = 3,
        });
        var original = await File.ReadAllBytesAsync(path);
        var manager = new JsonSettingsManager(path);

        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Write))
            await Assert.ThrowsAsync<IOException>(() => manager.LoadSettingsAsync());

        Assert.Equal(original, await File.ReadAllBytesAsync(path));
        var restored = await manager.LoadSettingsAsync();
        Assert.Equal("Graphite", restored.Appearance);
        Assert.Equal(3, restored.PollingIntervalIdleSec);
    }

    [Fact]
    public async Task SettingsSaveRetriesWhenWindowsTemporarilyLocksTheFile()
    {
        if (!OperatingSystem.IsWindows()) return;
        var path = Path.Combine(_directory, "settings.json");
        var manager = new JsonSettingsManager(path);
        await manager.SaveSettingsAsync(new AppSettings { Appearance = "Graphite" });

        Task save;
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            save = manager.SaveSettingsAsync(new AppSettings { Appearance = "Black", PollingIntervalIdleSec = 5 });
            await Task.Delay(125);
            Assert.Equal("Graphite", (await new JsonSettingsManager(path).LoadSettingsAsync()).Appearance);
        }
        await save;

        var restored = await new JsonSettingsManager(path).LoadSettingsAsync();
        Assert.Equal("Black", restored.Appearance);
        Assert.Equal(5, restored.PollingIntervalIdleSec);
    }

    [Fact]
    public async Task SettingsIgnoreNullProfilesAndPreserveValidPreferences()
    {
        var path = Path.Combine(_directory, "settings.json");
        const string contents = """
            {"Appearance":"Graphite","PollingIntervalIdleSec":3,"Profiles":[null,{"Id":"custom","MainProcessNames":null}],
             "LaunchProfiles":[null,{"Name":"My launch profile"}]}
            """;
        await File.WriteAllTextAsync(path, contents);

        var settings = await new JsonSettingsManager(path).LoadSettingsAsync();

        Assert.Equal("Graphite", settings.Appearance);
        Assert.Equal(3, settings.PollingIntervalIdleSec);
        Assert.Empty(Assert.Single(settings.Profiles, profile => profile.Id == "custom").MainProcessNames);
        Assert.Equal("My launch profile", Assert.Single(settings.LaunchProfiles).Name);
        Assert.Equal(contents, await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task HistoryIgnoresNullRowsAndKeepsExistingSessionsOnSave()
    {
        var path = Path.Combine(_directory, "history.json");
        const string contents = """[null,{"Id":"original","AppName":"Original"}]""";
        await File.WriteAllTextAsync(path, contents);
        var history = new JsonHistoryRepository(path);

        Assert.Equal("Original", Assert.Single(await history.GetAllSessionsAsync()).AppName);
        Assert.Equal(contents, await File.ReadAllTextAsync(path));
        await history.AddSessionAsync(new RenderSession { AppName = "New" });
        Assert.Equal(new[] { "New", "Original" }, (await history.GetAllSessionsAsync()).Select(session => session.AppName).Order());
    }

    [Fact]
    public async Task HistoryReadFailureDoesNotReplaceExistingRecordsOnTheNextSave()
    {
        if (!OperatingSystem.IsWindows()) return;
        var path = Path.Combine(_directory, "history.json");
        await new JsonHistoryRepository(path).AddSessionAsync(new RenderSession { AppName = "Original" });
        var history = new JsonHistoryRepository(path);

        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Write))
            await Assert.ThrowsAsync<IOException>(() => history.GetAllSessionsAsync());

        await history.AddSessionAsync(new RenderSession { AppName = "New" });

        var saved = await new JsonHistoryRepository(path).GetAllSessionsAsync();
        Assert.Equal(new[] { "New", "Original" }, saved.Select(session => session.AppName).Order());
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
