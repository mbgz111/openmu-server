namespace OpenMuS22.Configuration;

using Microsoft.Extensions.Logging;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.Initialization.CharacterClasses;

/// <summary>
/// Adds the showcase account of the demo mode: the character on which the new look of the client is judged.
/// Account "demo" (password "demo"), character "SoulMaster": Legendary set, Wings of Soul and Platina Staff.
/// </summary>
public static class DemoShowcase
{
    /// <summary>The login name and password of the showcase account.</summary>
    public const string AccountName = "demo";

    /// <summary>The coins of each kind which the showcase account has for the item shop.</summary>
    public const int ShopCoins = 5000;

    /// <summary>The name of the showcase character.</summary>
    public const string CharacterName = "SoulMaster";

    private const byte ItemLevel = 13;
    private const byte LegendarySet = 3;
    private const byte PlatinaStaff = 13;
    private const byte WingsOfSoul = 4;

    /// <summary>Skills which only exist during events, and the start of Nova.</summary>
    private static readonly HashSet<short> SkippedSkills = [58, 67, 68, 69, 70, 71, 210, 211, 212, 213];

    /// <summary>
    /// Adds the showcase account. A failure is logged and doesn't stop the server.
    /// </summary>
    /// <param name="contextProvider">The context provider with the created configuration.</param>
    /// <param name="loggerFactory">The logger factory.</param>
    /// <returns>The task.</returns>
    public static async Task AddAsync(IPersistenceContextProvider contextProvider, ILoggerFactory loggerFactory)
    {
        var logger = loggerFactory.CreateLogger(typeof(DemoShowcase));
        try
        {
            using var dataSource = new GameConfigurationDataSource(loggerFactory.CreateLogger<GameConfigurationDataSource>(), contextProvider);
            var configuration = (GameConfiguration)await dataSource.GetOwnerAsync().ConfigureAwait(false);
            var context = await dataSource.GetContextAsync(CancellationToken.None).ConfigureAwait(false);

            var account = context.CreateNew<Account>();
            account.LoginName = AccountName;
            account.PasswordHash = BCrypt.Net.BCrypt.HashPassword(AccountName);
            account.Vault = context.CreateNew<ItemStorage>();

            // Coins for the item shop (key X), so that buying can be tried in the demo.
            account.WCoinC = ShopCoins;
            account.WCoinP = ShopCoins;
            account.GoblinPoints = ShopCoins;
            account.Characters.Add(CreateSoulMaster(context, configuration));
            await context.SaveChangesAsync().ConfigureAwait(false);
            logger.LogInformation("Showcase account '{Account}' with the character '{Character}' added.", AccountName, CharacterName);
        }
        catch (InvalidOperationException ex)
        {
            logger.LogError(ex, "The showcase account couldn't be added.");
        }
    }

    private static Character CreateSoulMaster(IContext context, GameConfiguration configuration)
    {
        const int level = 400;
        var character = context.CreateNew<Character>();
        character.CharacterClass = configuration.CharacterClasses.First(c => c.Number == (byte)CharacterClassNumber.SoulMaster);
        character.Name = CharacterName;
        character.CharacterSlot = 0;
        character.CreateDate = DateTime.UtcNow;
        character.KeyConfiguration = new byte[30];
        foreach (var stat in character.CharacterClass.StatAttributes)
        {
            character.Attributes.Add(context.CreateNew<StatAttribute>(stat.Attribute, stat.BaseValue));
        }

        character.CurrentMap = character.CharacterClass.HomeMap
            ?? throw new InvalidOperationException("The Soul Master has no home map.");
        var spawnGate = character.CurrentMap.ExitGates.FirstOrDefault(g => g.IsSpawnGate)
            ?? throw new InvalidOperationException($"{character.CurrentMap.Name} has no spawn gate.");
        character.PositionX = (byte)((spawnGate.X1 + spawnGate.X2) / 2);
        character.PositionY = (byte)((spawnGate.Y1 + spawnGate.Y2) / 2);

        SetStat(character, Stats.Level, level);
        AddToStat(character, Stats.BaseStrength, 300);
        AddToStat(character, Stats.BaseAgility, 300);
        AddToStat(character, Stats.BaseVitality, 300);
        AddToStat(character, Stats.BaseEnergy, 1200);
        // Full health: the server limits the stored value by the maximum when the character enters the game.
        SetStat(character, Stats.CurrentHealth, ushort.MaxValue);
        character.Experience = NeededExperience(level);

        foreach (var skill in configuration.Skills.Where(s => s.QualifiedCharacters.Contains(character.CharacterClass) && s.Number < 300 && !SkippedSkills.Contains(s.Number)))
        {
            var entry = context.CreateNew<SkillEntry>();
            entry.Skill = skill;
            character.LearnedSkills.Add(entry);
        }

        var inventory = context.CreateNew<ItemStorage>();
        inventory.Money = 10000000;
        character.Inventory = inventory;
        inventory.Items.Add(CreateItem(context, configuration, 0, 5, PlatinaStaff));
        inventory.Items.Add(CreateItem(context, configuration, 2, 7, LegendarySet));
        inventory.Items.Add(CreateItem(context, configuration, 3, 8, LegendarySet));
        inventory.Items.Add(CreateItem(context, configuration, 4, 9, LegendarySet));
        inventory.Items.Add(CreateItem(context, configuration, 5, 10, LegendarySet));
        inventory.Items.Add(CreateItem(context, configuration, 6, 11, LegendarySet));
        inventory.Items.Add(CreateItem(context, configuration, 7, 12, WingsOfSoul));
        return character;
    }

    private static Item CreateItem(IContext context, GameConfiguration configuration, byte slot, byte group, byte number)
    {
        var item = context.CreateNew<Item>();
        item.Definition = configuration.Items.FirstOrDefault(d => d.Group == group && d.Number == number)
            ?? throw new InvalidOperationException($"The item {group}/{number} isn't in the configuration.");
        item.Level = ItemLevel;
        item.Durability = item.Definition.Durability;
        item.ItemSlot = slot;

        // Luck where the item can have it: it's what a kept +13 item usually has.
        if (item.Definition.PossibleItemOptions.SelectMany(o => o.PossibleOptions).FirstOrDefault(o => o.OptionType == ItemOptionTypes.Luck) is { } luck)
        {
            var link = context.CreateNew<ItemOptionLink>();
            link.ItemOption = luck;
            item.ItemOptions.Add(link);
        }

        return item;
    }

    /// <summary>The experience of a character which just reached the level (the formula of the game).</summary>
    private static long NeededExperience(long level)
    {
        var experience = 10 * (level + 8) * (level - 1) * (level - 1);
        return level < 256 ? experience : experience + (1000 * (level - 247) * (level - 256) * (level - 256));
    }

    private static void SetStat(Character character, AttributeDefinition definition, float value)
    {
        if (character.Attributes.FirstOrDefault(a => a.Definition == definition) is { } attribute)
        {
            attribute.Value = value;
        }
    }

    private static void AddToStat(Character character, AttributeDefinition definition, float value)
    {
        if (character.Attributes.FirstOrDefault(a => a.Definition == definition) is { } attribute)
        {
            attribute.Value += value;
        }
    }
}
