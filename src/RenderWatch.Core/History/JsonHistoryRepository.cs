using System.Text;
using RenderWatch.Core.Models;
using RenderWatch.Core.Storage;

namespace RenderWatch.Core.History;

public class JsonHistoryRepository : IHistoryRepository
{
    private readonly string _filePath;
    private List<RenderSession> _sessions = new();
    private readonly SemaphoreSlim _lock = new(1, 1);
    private bool _isLoaded;

    public JsonHistoryRepository(string? customPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customPath))
        {
            _filePath = customPath;
        }
        else
        {
            string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RenderWatch");
            Directory.CreateDirectory(appData);
            _filePath = Path.Combine(appData, "history.json");
        }
    }

    private async Task EnsureLoadedAsync()
    {
        if (_isLoaded) return;

        _sessions = await JsonDataFile.ReadAsync<List<RenderSession>>(_filePath) ?? [];
        _sessions.RemoveAll(static session => session is null);
        _isLoaded = true;
    }

    private async Task SaveInternalAsync(List<RenderSession> sessions)
    {
        await JsonDataFile.WriteAsync(_filePath, sessions);
        _sessions = sessions;
    }

    public async Task<IReadOnlyList<RenderSession>> GetAllSessionsAsync()
    {
        await _lock.WaitAsync();
        try
        {
            await EnsureLoadedAsync();
            return _sessions.OrderByDescending(s => s.StartTime).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task AddSessionAsync(RenderSession session)
    {
        await _lock.WaitAsync();
        try
        {
            await EnsureLoadedAsync();
            await SaveInternalAsync([.. _sessions, session]);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task UpdateSessionAsync(RenderSession session)
    {
        await _lock.WaitAsync();
        try
        {
            await EnsureLoadedAsync();
            int index = _sessions.FindIndex(s => s.Id == session.Id);
            if (index >= 0)
            {
                var sessions = new List<RenderSession>(_sessions);
                sessions[index] = session;
                await SaveInternalAsync(sessions);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task DeleteSessionAsync(string id)
    {
        await _lock.WaitAsync();
        try
        {
            await EnsureLoadedAsync();
            if (_sessions.Exists(s => s.Id == id))
                await SaveInternalAsync(_sessions.FindAll(s => s.Id != id));
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task ClearAllAsync()
    {
        await _lock.WaitAsync();
        try
        {
            await EnsureLoadedAsync();
            await SaveInternalAsync([]);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task ExportToCsvAsync(string filePath, IEnumerable<RenderSession>? sessions = null)
    {
        await _lock.WaitAsync();
        try
        {
            await EnsureLoadedAsync();
            var targetList = sessions?.ToList() ?? _sessions.OrderByDescending(s => s.StartTime).ToList();

            var sb = new StringBuilder();
            sb.AppendLine("ID,SceneName,AppName,ProfileName,StartTime,EndTime,Duration,FinalStatus,AvgCpuUsage,PeakCpuUsage,AvgGpuUsage,PeakGpuUsage,MaxCpuTemp,MaxGpuTemp,PeakRamGb,PeakVramGb,UserNotes");

            foreach (var s in targetList)
            {
                sb.AppendLine(string.Join(",",
                    EscapeCsv(s.Id),
                    EscapeCsv(s.SceneName),
                    EscapeCsv(s.AppName),
                    EscapeCsv(s.ProfileName),
                    EscapeCsv(s.StartTime.ToString("yyyy-MM-dd HH:mm:ss")),
                    EscapeCsv(s.EndTime?.ToString("yyyy-MM-dd HH:mm:ss") ?? ""),
                    EscapeCsv(s.Duration.ToString(@"hh\:mm\:ss")),
                    EscapeCsv(s.FinalStatus.ToDisplayName()),
                    s.AvgCpuUsage?.ToString("F1") ?? "",
                    s.PeakCpuUsage?.ToString("F1") ?? "",
                    s.AvgGpuUsage?.ToString("F1") ?? "",
                    s.PeakGpuUsage?.ToString("F1") ?? "",
                    s.MaxCpuTemp?.ToString("F0") ?? "",
                    s.MaxGpuTemp?.ToString("F0") ?? "",
                    s.PeakRamGb?.ToString("F1") ?? "",
                    s.PeakVramGb?.ToString("F1") ?? "",
                    EscapeCsv(s.UserNotes)
                ));
            }

            await File.WriteAllTextAsync(filePath, sb.ToString(), Encoding.UTF8);
        }
        finally
        {
            _lock.Release();
        }
    }

    private static string EscapeCsv(string value)
    {
        if (string.IsNullOrEmpty(value)) return "\"\"";
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        return $"\"{value}\"";
    }
}
