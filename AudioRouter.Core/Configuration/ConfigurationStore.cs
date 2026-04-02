using System.Text.Json;
using System.Text.Json.Serialization;
using AudioRouter.Core.Models;

namespace AudioRouter.Core.Configuration;

public sealed class ConfigurationStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public ConfigurationStore(string? filePath = null)
    {
        FilePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AudioRouter",
            "router-config.json");
    }

    public string FilePath { get; }

    public async Task<RouterConfiguration> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(FilePath))
        {
            return RouterConfiguration.CreateDefault();
        }

        await using var stream = File.OpenRead(FilePath);
        var configuration = await JsonSerializer.DeserializeAsync<RouterConfiguration>(stream, SerializerOptions, cancellationToken)
            .ConfigureAwait(false);

        return configuration ?? RouterConfiguration.CreateDefault();
    }

    public async Task SaveAsync(RouterConfiguration configuration, CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        configuration.LastSavedAt = DateTimeOffset.UtcNow;

        await using var stream = File.Create(FilePath);
        await JsonSerializer.SerializeAsync(stream, configuration, SerializerOptions, cancellationToken).ConfigureAwait(false);
    }
}
