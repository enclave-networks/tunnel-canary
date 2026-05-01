using System.Text.Json;

namespace TunnelCanary.Data;

public class JsonStateStore
{
    private readonly string _filePath;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public AppState State { get; private set; } = new();

    public JsonStateStore(string filePath)
    {
        _filePath = filePath;
    }

    public async Task LoadAsync()
    {
        await _lock.WaitAsync();
        try
        {
            if (!File.Exists(_filePath))
            {
                return;
            }

            var json = await File.ReadAllTextAsync(_filePath);
            State = JsonSerializer.Deserialize<AppState>(json, JsonOptions) ?? new AppState();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task MutateAsync(Action<AppState> mutation)
    {
        await _lock.WaitAsync();
        try
        {
            mutation(State);

            var parentDir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            var tempPath = _filePath + ".tmp";
            var json = JsonSerializer.Serialize(State, JsonOptions);
            await File.WriteAllTextAsync(tempPath, json);
            File.Move(tempPath, _filePath, overwrite: true);
        }
        finally
        {
            _lock.Release();
        }
    }
}
