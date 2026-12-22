namespace BossesHaveTarcoins;

using System.Reflection;
using System.Text.Json;
using SPTarkov.Server.Core.DI;

public class ConfigProvider(TarcoinsModConfig config) : IOnDIConstruct
{
    private static readonly string ConfigPath = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? throw new InvalidOperationException(), "config.json");

    private readonly SemaphoreSlim _saveLock = new(1, 1);

    internal Action<TarcoinsModConfig>? SettingsSaved { get; set; }

    public async Task SaveAsync(double chance, bool includeFollowers, Dictionary<int, int> stackSizeWeights, int maxInRaid)
    {
        await _saveLock.WaitAsync();
        try
        {
            var updatedConfig = new TarcoinsModConfig { TarcoinChance = chance, IncludeFollowers = includeFollowers, StackSizeWeights = stackSizeWeights, MaxInRaid = maxInRaid };
            var temporaryPath = ConfigPath + ".tmp";
            try
            {
                await SaveConfigToDiskAsync(updatedConfig, temporaryPath, CancellationToken.None);
                File.Move(temporaryPath, ConfigPath, true);
                SettingsSaved?.Invoke(updatedConfig);
                config.TarcoinChance = chance;
                config.IncludeFollowers = includeFollowers;
                config.StackSizeWeights = stackSizeWeights;
                config.MaxInRaid = maxInRaid;
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }
        finally
        {
            _saveLock.Release();
        }
    }

    public static async Task OnDIConstructAsync(IServiceCollection serviceCollection, CancellationToken ct)
    {
        TarcoinsModConfig config = await LoadConfigFromDiskAsync(ct);
        serviceCollection.AddSingleton(config);
        serviceCollection.AddSingleton<ConfigProvider>();
    }

    private static async Task<TarcoinsModConfig> LoadConfigFromDiskAsync(CancellationToken ct)
    {
        if (!File.Exists(ConfigPath))
        {
            var defaultConfig = new TarcoinsModConfig();
            await SaveConfigToDiskAsync(defaultConfig, ConfigPath, ct);
            return defaultConfig;
        }

        await using FileStream stream = File.OpenRead(ConfigPath);
        var config = await JsonSerializer.DeserializeAsync<TarcoinsModConfig>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }, ct);

        config ??= new TarcoinsModConfig();
        var weights = config.StackSizeWeights?
            .Where(entry => entry.Key is >= 1 and <= TarcoinsModConfig.MaxStackSize && entry.Value > 0)
            .ToDictionary(entry => entry.Key, entry => entry.Value);
        config.StackSizeWeights = weights is { Count: > 0 } ? weights : new TarcoinsModConfig().StackSizeWeights;
        if (config.MaxInRaid < 1)
        {
            config.MaxInRaid = TarcoinsModConfig.DefaultMaxInRaid;
        }

        return config;
    }

    private static async Task SaveConfigToDiskAsync(TarcoinsModConfig config, string path, CancellationToken ct)
    {
        await using FileStream stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, config, new JsonSerializerOptions { WriteIndented = true }, ct);
    }
}
