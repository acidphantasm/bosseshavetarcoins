namespace BossesHaveTarcoins;

public class TarcoinsModConfig {
    public const int MaxStackSize = 100;
    public const int DefaultMaxInRaid = 100;

    public Dictionary<int, int> StackSizeWeights { get; set; } = new()
    {
        { 1, 10 },
        { 5, 20 },
        { 10, 25 },
        { 25, 25 },
        { 50, 15 },
        { 75, 5 }
    };

    public double TarcoinChance { get; set; } = 50;
    public int MaxInRaid { get; set; } = DefaultMaxInRaid;
    public bool IncludeFollowers { get; set; } = false;
}
