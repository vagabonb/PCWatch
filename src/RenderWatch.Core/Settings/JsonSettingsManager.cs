using RenderWatch.Core.Models;
using RenderWatch.Core.Storage;

namespace RenderWatch.Core.Settings;

public class JsonSettingsManager : ISettingsManager
{
    private readonly string _filePath;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private AppSettings? _cachedSettings;
    public event Action? SaveFailed;

    public JsonSettingsManager(string? customPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customPath))
        {
            _filePath = customPath;
        }
        else
        {
            string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RenderWatch");
            Directory.CreateDirectory(appData);
            _filePath = Path.Combine(appData, "settings.json");
        }
    }

    public async Task<AppSettings> LoadSettingsAsync()
    {
        await _lock.WaitAsync();
        try
        {
            if (_cachedSettings != null) return _cachedSettings;

            var settings = await JsonDataFile.ReadAsync<AppSettings>(_filePath);
            if (settings is null)
            {
                settings = AppSettings.CreateDefault();
                await JsonDataFile.WriteAsync(_filePath, settings);
            }
            else
            {
                EnsureDefaultProfiles(settings);
            }
            return _cachedSettings = settings;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task SaveSettingsAsync(AppSettings settings)
    {
        await _lock.WaitAsync();
        try
        {
            await JsonDataFile.WriteAsync(_filePath, settings);
            _cachedSettings = settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SaveFailed?.Invoke();
            throw;
        }
        finally
        {
            _lock.Release();
        }
    }

    private static void EnsureDefaultProfiles(AppSettings settings)
    {
        settings.Profiles ??= [];
        settings.Profiles.RemoveAll(static profile => profile is null);
        foreach (var profile in settings.Profiles)
        {
            profile.MainProcessNames ??= [];
            profile.AssociatedProcessNames ??= [];
            profile.LogCompletionPatterns ??= [];
        }
        settings.LaunchProfiles ??= [];
        settings.LaunchProfiles.RemoveAll(static profile => profile is null);
        var defaults = RenderProfile.GetDefaultProfiles();
        foreach (var def in defaults)
        {
            if (!settings.Profiles.Any(p => p.Id == def.Id))
            {
                settings.Profiles.Insert(0, def);
            }
        }
    }
}
