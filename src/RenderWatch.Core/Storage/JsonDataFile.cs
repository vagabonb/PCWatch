using System.Text;
using System.Text.Json;

namespace RenderWatch.Core.Storage;

internal static class JsonDataFile
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    internal static async Task<T?> ReadAsync<T>(string path) where T : class
    {
        string json;
        try
        {
            json = await RetrySharingAsync(() => File.ReadAllTextAsync(path, Encoding.UTF8)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json) ?? throw new JsonException("A JSON object or list was expected.");
        }
        catch (JsonException)
        {
            await RetrySharingAsync(() =>
            {
                File.Copy(path, path + ".corrupt.bak", overwrite: true);
                return Task.FromResult(true);
            }).ConfigureAwait(false);
            return null;
        }
    }

    internal static async Task WriteAsync<T>(string path, T value)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string json = JsonSerializer.Serialize(value, WriteOptions);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, json, Encoding.UTF8).ConfigureAwait(false);
            await RetrySharingAsync(() =>
            {
                try { File.Replace(temporary, path, destinationBackupFileName: null); }
                catch (FileNotFoundException) { File.Move(temporary, path); }
                return Task.FromResult(true);
            }).ConfigureAwait(false);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static async Task<T> RetrySharingAsync<T>(Func<Task<T>> operation)
    {
        for (int delay = 50; ; delay *= 2)
        {
            try { return await operation().ConfigureAwait(false); }
            catch (IOException ex) when (delay <= 400 && (ex.HResult & 0xFFFF) is 32 or 33)
            {
                await Task.Delay(delay).ConfigureAwait(false);
            }
        }
    }
}
