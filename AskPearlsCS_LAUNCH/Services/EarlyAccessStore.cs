using System.Text.Json;
using AskPearlsCS_LAUNCH.Models;
namespace AskPearlsCS_LAUNCH.Services;
public sealed class EarlyAccessStore(IConfiguration config, IWebHostEnvironment env) {
    private readonly SemaphoreSlim gate = new(1, 1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public async Task AddAsync(EarlyAccessSubscriber subscriber, CancellationToken ct) {
        var folder = Path.GetFullPath(config["EarlyAccess:StorageDirectory"] ?? "PrivateData", env.ContentRootPath);
        var web = Path.GetFullPath(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"));
        var relative = Path.GetRelativePath(web, folder);
        if (relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar) && !Path.IsPathRooted(relative))
            throw new InvalidOperationException("Subscriber storage must be outside wwwroot.");
        await gate.WaitAsync(ct);
        string? temp = null;
        try {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "askpearls_early_access_subscribers.json");
            // Exclusive lock also serializes overlapping IIS worker processes.
            FileStream? handle = null;
            for (int attempt = 0; handle is null; attempt++) {
                try { handle = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException) when (attempt < 50) { await Task.Delay(100, ct); }
            }
            using (handle) {
                List<EarlyAccessSubscriber> entries = [];
                if (File.Exists(path)) {
                    await using var input = File.OpenRead(path);
                    entries = await JsonSerializer.DeserializeAsync<List<EarlyAccessSubscriber>>(input, Json, ct)
                        ?? throw new InvalidDataException("Invalid subscriber JSON.");
                }
                if (entries.Any(x => string.Equals(x.Email, subscriber.Email, StringComparison.OrdinalIgnoreCase))) return;
                entries.Add(subscriber);
                temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    await JsonSerializer.SerializeAsync(output, entries, Json, ct);
                    await output.FlushAsync(ct);
                    output.Flush(true);
                }
                File.Move(temp, path, true);
                temp = null;
            }
        } finally {
            try { if (temp is not null) File.Delete(temp); } finally { gate.Release(); }
        }
    }
}
