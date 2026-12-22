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
    GlobalTable globalTable,
    BotConfig botConfig,
    TarcoinsModConfig config,
    ConfigProvider configProvider)
    : IOnLoad
{
    private readonly Dictionary<string, bool> _addedToPool = new();

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        ApplySettings(config);
        configProvider.SettingsSaved = ApplySettings;

        return Task.CompletedTask;
    }

    private void ApplySettings(TarcoinsModConfig settings)
    {
        var globalConfig = globalTable.Configuration;
        var restrictions = globalConfig.RestrictionsInRaid;
        var tarcoinRestriction = Array.Find(restrictions, entry => entry.TemplateId == ItemTpl.MONEY_TARCOIN);
        if (tarcoinRestriction is null)
        {
            globalConfig.RestrictionsInRaid = [.. restrictions, new RestrictionsInRaid { TemplateId = ItemTpl.MONEY_TARCOIN, MaxInRaid = settings.MaxInRaid }];
        }
        else
        {
            tarcoinRestriction.MaxInRaid = settings.MaxInRaid;
        }

        EditBots(settings.TarcoinChance, settings.IncludeFollowers, settings.StackSizeWeights);
    }

    private void EditBots(double chance, bool includeFollowers, Dictionary<int, int> stackSizeWeights)
    {
        var currencyStackSize = new Dictionary<string, Dictionary<string, Dictionary<string, double>>>(botConfig.CurrencyStackSize, botConfig.CurrencyStackSize.Comparer);
        var defaultStackSizes = currencyStackSize.TryGetValue("default", out var existingStackSizes)
            ? new Dictionary<string, Dictionary<string, double>>(existingStackSizes, existingStackSizes.Comparer)
            : new Dictionary<string, Dictionary<string, double>>();
        
        defaultStackSizes[ItemTpl.MONEY_TARCOIN] = stackSizeWeights.ToDictionary(
            entry => entry.Key.ToString(System.Globalization.CultureInfo.InvariantCulture),
            entry => (double)entry.Value);
        
        currencyStackSize["default"] = defaultStackSizes;
        botConfig.CurrencyStackSize = currencyStackSize;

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
