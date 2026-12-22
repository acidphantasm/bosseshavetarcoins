using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace BossesHaveTarcoins;

[Injectable(TypePriority = OnLoadOrder.PostLoad + 1)]
public class BossesHaveTarcoinsOnLoad(
    BotTable botTable,
    BotConfig botConfig,
    TarcoinsModConfig config,
    ConfigProvider configProvider)
    : IOnLoad
{
    private readonly Dictionary<string, bool> _addedToPool = new();

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        if (!botConfig.CurrencyStackSize.TryGetValue("default", out var defaultStackSizes))
        {
            defaultStackSizes = new Dictionary<string, Dictionary<string, double>>();
            botConfig.CurrencyStackSize.Add("default", defaultStackSizes);
        }

        defaultStackSizes.TryAdd(ItemTpl.MONEY_TARCOIN, new Dictionary<string, double> { { "1", 1 }, { "3", 1 }, { "5", 1 }, { "10", 1 } });

        EditBots(config.TarcoinChance, config.IncludeFollowers);
        configProvider.SettingsSaved = EditBots;

        return Task.CompletedTask;
    }

    private void EditBots(double chance, bool includeFollowers)
    {
        chance = Math.Clamp(chance, 0, 100);

        var guaranteedLoot = new Dictionary<string, Dictionary<MongoId, double>>(botConfig.GuaranteedLoot, botConfig.GuaranteedLoot.Comparer);
        foreach (var (key, botType) in botTable.Types)
        {
            if (botType is null)
            {
                continue;
            }

            var botName = key.ToLowerInvariant();
            var isBoss = botName.Contains("boss");
            if (!isBoss && !botName.Contains("follower"))
            {
                continue;
            }

            var rollChance = isBoss || includeFollowers ? chance : 0;
            EditLoot(guaranteedLoot, botName, botType.BotInventory.Items, botType.BotGeneration, rollChance);

            if (botType.DifficultyVariants is null)
            {
                continue;
            }

            foreach (var (difficulty, variant) in botType.DifficultyVariants)
            {
                EditLoot(guaranteedLoot, $"{botName}/{difficulty}", variant.BotInventory.Items, variant.BotGeneration, rollChance);
            }
        }

        botConfig.GuaranteedLoot = guaranteedLoot;
    }

    private void EditLoot(Dictionary<string, Dictionary<MongoId, double>> guaranteedLoot, string lootKey, ItemPools pools, Generation generation, double chance)
    {
        guaranteedLoot.TryGetValue(lootKey, out var currentLoot);
        if (!_addedToPool.TryGetValue(lootKey, out var addedToPool))
        {
            if (currentLoot?.ContainsKey(ItemTpl.MONEY_TARCOIN) == true)
            {
                return;
            }

            var currencyWhitelist = generation?.Items?.Currency?.Whitelist;
            addedToPool = currencyWhitelist is { Count: > 0 }
                ? currencyWhitelist.TryAdd(ItemTpl.MONEY_TARCOIN, 1)
                : pools.Backpack?.ContainsKey(ItemTpl.MONEY_TARCOIN) != true
                    && pools.TacticalVest?.ContainsKey(ItemTpl.MONEY_TARCOIN) != true
                    && pools.SpecialLoot?.ContainsKey(ItemTpl.MONEY_TARCOIN) != true
                    && pools.Pockets.TryAdd(ItemTpl.MONEY_TARCOIN, 1);

            _addedToPool.Add(lootKey, addedToPool);
        }

        var updatedLoot = currentLoot is null
            ? new Dictionary<MongoId, double>()
            : new Dictionary<MongoId, double>(currentLoot, currentLoot.Comparer);

        if (chance > 0 || addedToPool)
        {
            updatedLoot[ItemTpl.MONEY_TARCOIN] = chance;
        }
        else
        {
            updatedLoot.Remove(ItemTpl.MONEY_TARCOIN);
        }

        if (updatedLoot.Count > 0)
        {
            guaranteedLoot[lootKey] = updatedLoot;
        }
        else
        {
            guaranteedLoot.Remove(lootKey);
        }
    }
}
