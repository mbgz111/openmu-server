namespace MuTrueborn.Configuration;

using System.Globalization;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence;
using MuTrueborn.MomuImport;

/// <summary>
/// Takes the values of a MOMU catalog over into an existing OpenMU game configuration.
/// Only entries which the configuration already has are changed: the item and monster logic of OpenMU
/// (options, skills, power-up tables, drop groups) stays as it is, only the numbers follow MOMU.
/// What the catalog has in addition is listed in the report, for the next steps.
/// </summary>
public sealed class MomuOverlay
{
    /// <summary>
    /// The MOMU class columns of the seven classes of OpenMU, with the number of their first class in OpenMU.
    /// </summary>
    private static readonly (string Column, byte BaseClassNumber)[] ClassColumns =
    [
        ("DW", 0), ("DK", 4), ("FE", 8), ("MG", 12), ("DL", 16), ("SU", 20), ("RF", 24),
    ];

    /// <summary>
    /// The MOMU item columns with the attributes which OpenMU uses for them, depending on the kind of item.
    /// </summary>
    private static readonly (string Column, AttributeDefinition[] Attributes)[] ItemPowerUps =
    [
        ("DamageMin", [Stats.MinimumPhysBaseDmgByWeapon]),
        ("DamageMax", [Stats.MaximumPhysBaseDmgByWeapon]),
        ("AttackSpeed", [Stats.AttackSpeedByWeapon, Stats.AttackSpeedAny]),
        ("Defense", [Stats.DefenseBase, Stats.DefenseShield]),
        ("DefenseSuccessRate", [Stats.DefenseRatePvm]),
    ];

    /// <summary>
    /// The attributes of the magic power of staffs, books and scepters. OpenMU keeps half of the value of the item file.
    /// </summary>
    private static readonly AttributeDefinition[] RiseAttributes = [Stats.StaffRise, Stats.BookRise, Stats.ScepterRise];

    private static readonly (string Column, AttributeDefinition Attribute)[] ItemRequirements =
    [
        ("RequireLevel", Stats.Level),
        ("RequireStrength", Stats.TotalStrengthRequirementValue),
        ("RequireDexterity", Stats.TotalAgilityRequirementValue),
        ("RequireEnergy", Stats.TotalEnergyRequirementValue),
        ("RequireVitality", Stats.TotalVitalityRequirementValue),
        ("RequireLeadership", Stats.TotalLeadershipRequirementValue),
    ];

    private static readonly (string Column, AttributeDefinition Attribute)[] MonsterAttributes =
    [
        ("Level", Stats.Level),
        ("MaxLife", Stats.MaximumHealth),
        ("DamageMin", Stats.MinimumPhysBaseDmg),
        ("DamageMax", Stats.MaximumPhysBaseDmg),
        ("Defense", Stats.DefenseBase),
        ("AttackRate", Stats.AttackRatePvm),
        ("DefenseRate", Stats.DefenseRatePvm),
        ("Resistance1", Stats.IceResistance),
        ("Resistance2", Stats.PoisonResistance),
        ("Resistance3", Stats.LightningResistance),
        ("Resistance4", Stats.FireResistance),
    ];

    /// <summary>
    /// The last item group of equipment: weapons (0-5), shields (6) and armor (7-11). Wings (in group 12) count as equipment too.
    /// </summary>
    private const int MaximumEquipmentGroup = 11;

    /// <summary>
    /// The monsters of the Imperial Guardian event (504-528). MOMU keeps small base values for them and multiplies
    /// them per event level (Event\ImperialGuardian.ini), while OpenMU keeps the final values, so they stay as they are.
    /// </summary>
    private static readonly (int First, int Last) EventScaledMonsters = (504, 528);

    private readonly IContext _context;
    private readonly GameConfiguration _configuration;
    private readonly OverlayReport _report = new();
    private readonly Dictionary<string, CharacterClass[]> _classChains = [];

    /// <summary>The bonus tables of the magic power, by attribute and by parity (0 = even, 1 = odd), as the items of the configuration use them.</summary>
    private readonly Dictionary<(AttributeDefinition Attribute, int Parity), ItemLevelBonusTable> _riseTables = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="MomuOverlay"/> class.
    /// </summary>
    /// <param name="context">The context of the configuration, which creates new requirements and attributes.</param>
    /// <param name="configuration">The game configuration which gets changed.</param>
    public MomuOverlay(IContext context, GameConfiguration configuration)
    {
        this._context = context;
        this._configuration = configuration;
        foreach (var (column, baseNumber) in ClassColumns)
        {
            var chain = new List<CharacterClass>();
            var current = configuration.CharacterClasses.FirstOrDefault(c => c.Number == baseNumber);
            while (current is not null && !chain.Contains(current))
            {
                chain.Add(current);
                current = current.NextGenerationClass;
            }

            this._classChains[column] = [.. chain];
        }

        foreach (var rise in configuration.Items.SelectMany(i => i.BasePowerUpAttributes))
        {
            if (rise is { TargetAttribute: { } attribute, BonusPerLevelTable: { } table } && RiseAttributes.Contains(attribute))
            {
                this._riseTables.TryAdd((attribute, (int)Math.Round(rise.BaseValue * 2) % 2), table);
            }
        }
    }

    /// <summary>
    /// Applies the items, monsters, spawns, gates and map settings of the catalog.
    /// </summary>
    /// <param name="catalog">The catalog.</param>
    /// <returns>The report of what changed.</returns>
    public async ValueTask<OverlayReport> ApplyAsync(Catalog catalog)
    {
        var items = this._configuration.Items.ToDictionary(i => (i.Group, i.Number));
        foreach (var entry in catalog.Items)
        {
            if (entry.Group is < 0 or > byte.MaxValue || !items.TryGetValue(((byte)entry.Group, (short)entry.Number), out var item))
            {
                this._report.Missing.Add($"Item {entry.Group}:{entry.Number} {entry.Name}");
                continue;
            }

            if (entry.Group > MaximumEquipmentGroup && !IsWing(item))
            {
                // Wings, pets, jewels, potions and the like carry other meanings in the same columns; they follow later.
                this._report.LeftItems++;
                continue;
            }

            this._report.ComparedItems++;
            this.ApplyItem(entry, item);
        }

        var monsters = this._configuration.Monsters.ToDictionary(m => (int)m.Number);
        foreach (var entry in catalog.Monsters)
        {
            if (!monsters.TryGetValue(entry.Index, out var monster))
            {
                this._report.Missing.Add($"Monster {entry.Index} {entry.Name}");
                continue;
            }

            if (monster.ObjectKind != NpcObjectKind.Monster)
            {
                continue;
            }

            if (entry.Index >= EventScaledMonsters.First && entry.Index <= EventScaledMonsters.Last)
            {
                this._report.Skipped.Add($"Monster {entry.Index} {entry.Name}: scaled by the Imperial Guardian event in MOMU, left as it is");
                continue;
            }

            this._report.ComparedMonsters++;
            this.ApplyMonster(entry, monster);
        }

        await new MapOverlay(this._context, this._configuration, this._report).ApplyAsync(catalog).ConfigureAwait(false);
        await new DropOverlay(this._context, this._configuration, this._report).ApplyAsync(catalog).ConfigureAwait(false);
        return this._report;
    }

    /// <summary>
    /// Determines the classes of OpenMU which may use an item, from the stage value of a MOMU class column.
    /// The value is the class evolution which is required: 1 = first class, 2 = second, 3 = third, 4 and 5 = fourth and fifth.
    /// MG, DL and RF have no second class, so their third class is the second class of OpenMU.
    /// </summary>
    /// <param name="chain">The classes of OpenMU of one class, first class first.</param>
    /// <param name="stage">The MOMU stage value.</param>
    /// <returns>The qualified classes; <c>null</c> if OpenMU has no class of this stage.</returns>
    internal static IEnumerable<CharacterClass>? QualifiedClasses(CharacterClass[] chain, int stage)
    {
        if (stage <= 0)
        {
            return [];
        }

        var index = chain.Length >= 3 ? stage - 1 : (stage >= 3 ? stage - 2 : 0);
        return index < chain.Length ? chain[index..] : null;
    }

    private static bool IsWing(ItemDefinition item)
        => item.BasePowerUpAttributes.Any(p => p.TargetAttribute == Stats.IsWingEquipped);

    private static int? GetInt(Dictionary<string, string> values, string column)
        => values.TryGetValue(column, out var text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    private void ApplyItem(ItemEntry entry, ItemDefinition item)
    {
        var name = $"Item {entry.Group}:{entry.Number} {entry.Name}";
        var values = entry.Values;

        if (GetInt(values, "Width") is { } width && width != item.Width)
        {
            this._report.Changed(name, "Width", item.Width, width);
            item.Width = (byte)width;
        }

        if (GetInt(values, "Height") is { } height && height != item.Height)
        {
            this._report.Changed(name, "Height", item.Height, height);
            item.Height = (byte)height;
        }

        if (GetInt(values, "Level") is { } dropLevel && dropLevel != item.DropLevel)
        {
            if (dropLevel > byte.MaxValue)
            {
                this._report.Skipped.Add($"{name}: drop level {dropLevel} is too high");
            }
            else
            {
                this._report.Changed(name, "DropLevel", item.DropLevel, dropLevel);
                item.DropLevel = (byte)dropLevel;
            }
        }

        // Staffs and books keep their durability in the magic durability column.
        var durabilityColumn = GetInt(values, "Durability") is 0 && GetInt(values, "MagicDurability") > 0 ? "MagicDurability" : "Durability";
        if (GetInt(values, durabilityColumn) is { } durability && durability != item.Durability && durability is > 0 and <= byte.MaxValue)
        {
            this._report.Changed(name, "Durability", item.Durability, durability);
            item.Durability = (byte)durability;
        }

        if (GetInt(values, "Drop") is { } drop && (drop != 0) != item.DropsFromMonsters)
        {
            this._report.Changed(name, "DropsFromMonsters", item.DropsFromMonsters, drop != 0);
            item.DropsFromMonsters = drop != 0;
        }

        foreach (var (column, attributes) in ItemPowerUps)
        {
            if (GetInt(values, column) is not { } value)
            {
                continue;
            }

            var powerUp = item.BasePowerUpAttributes.FirstOrDefault(p => p.TargetAttribute is { } a && attributes.Contains(a));
            if (powerUp is null)
            {
                if (value != 0)
                {
                    this._report.Skipped.Add($"{name}: {column} {value}, but OpenMU has no such value for the item");
                }

                continue;
            }

            if (Math.Abs(powerUp.BaseValue - value) > 0.001f)
            {
                this._report.Changed(name, column, powerUp.BaseValue, value);
                powerUp.BaseValue = value;
            }
        }

        this.ApplyMagicPower(name, item, GetInt(values, "MagicDamageRate") ?? 0);

        foreach (var (column, attribute) in ItemRequirements)
        {
            this.ApplyRequirement(name, item, attribute, GetInt(values, column) ?? 0);
        }

        this.ApplyClasses(name, entry, item);
    }

    private void ApplyMagicPower(string name, ItemDefinition item, int magicPower)
    {
        var rise = item.BasePowerUpAttributes.FirstOrDefault(p => p.TargetAttribute is { } a && RiseAttributes.Contains(a));
        if (rise is null)
        {
            if (magicPower != 0 && item.Group == 5)
            {
                this._report.Skipped.Add($"{name}: MagicDamageRate {magicPower}, but OpenMU has no magic power for the item");
            }

            return;
        }

        var current = (int)Math.Round(rise.BaseValue * 2);
        if (current == magicPower)
        {
            return;
        }

        // The bonus table per item level depends on whether the magic power is even or odd.
        if (current % 2 != magicPower % 2)
        {
            if (!this._riseTables.TryGetValue((rise.TargetAttribute!, magicPower % 2), out var table))
            {
                this._report.Skipped.Add($"{name}: MagicDamageRate {current} -> {magicPower} changes between even and odd, and no item has the other bonus table");
                return;
            }

            rise.BonusPerLevelTable = table;
        }

        this._report.Changed(name, "MagicDamageRate", current, magicPower);
        rise.BaseValue = magicPower / 2.0f;
    }

    private void ApplyRequirement(string name, ItemDefinition item, AttributeDefinition attribute, int value)
    {
        var requirement = item.Requirements.FirstOrDefault(r => r.Attribute == attribute && r.MinimumItemLevel is null);
        if (requirement is null)
        {
            if (value == 0)
            {
                return;
            }

            requirement = this._context.CreateNew<AttributeRequirement>();
            requirement.Attribute = this.Persistent(attribute);
            item.Requirements.Add(requirement);
            this._report.Changed(name, attribute.Designation ?? attribute.Id.ToString(), null, value);
        }
        else if (requirement.MinimumValue != value)
        {
            this._report.Changed(name, attribute.Designation ?? attribute.Id.ToString(), requirement.MinimumValue, value);
        }

        // A requirement of 0 is kept with 0 instead of being removed, so nothing is deleted from the database.
        requirement.MinimumValue = value;
    }

    private void ApplyClasses(string name, ItemEntry entry, ItemDefinition item)
    {
        var qualified = new HashSet<CharacterClass>();
        foreach (var (column, _) in ClassColumns)
        {
            var stage = entry.Classes.GetValueOrDefault(column);
            if (QualifiedClasses(this._classChains[column], stage) is not { } classes)
            {
                this._report.Skipped.Add($"{name}: {column} needs class stage {stage}, which OpenMU doesn't have; classes unchanged");
                return;
            }

            qualified.UnionWith(classes);
        }

        var known = this._classChains.Values.SelectMany(c => c).ToHashSet();
        var current = item.QualifiedCharacters.Where(known.Contains).ToHashSet();
        if (current.SetEquals(qualified))
        {
            return;
        }

        this._report.Changed(name, "Classes", string.Join(",", current.Select(c => c.Number).Order()), string.Join(",", qualified.Select(c => c.Number).Order()));
        foreach (var removed in current.Except(qualified))
        {
            item.QualifiedCharacters.Remove(removed);
        }

        foreach (var added in qualified.Except(current))
        {
            item.QualifiedCharacters.Add(added);
        }
    }

    private void ApplyMonster(MonsterEntry entry, MonsterDefinition monster)
    {
        var name = $"Monster {entry.Index} {entry.Name}";
        var values = entry.Values;
        foreach (var (column, attribute) in MonsterAttributes)
        {
            if (GetInt(values, column) is not { } value)
            {
                continue;
            }

            var current = monster.Attributes.FirstOrDefault(a => a.AttributeDefinition == attribute);
            if (current is null)
            {
                if (value == 0)
                {
                    continue;
                }

                current = this._context.CreateNew<MonsterAttribute>();
                current.AttributeDefinition = this.Persistent(attribute);
                monster.Attributes.Add(current);
                this._report.Changed(name, column, null, value);
            }
            else if (Math.Abs(current.Value - value) > 0.001f)
            {
                this._report.Changed(name, column, current.Value, value);
            }

            current.Value = value;
        }

        if (GetInt(values, "MoveRange") is { } moveRange && moveRange != monster.MoveRange)
        {
            this._report.Changed(name, "MoveRange", monster.MoveRange, moveRange);
            monster.MoveRange = (byte)moveRange;
        }

        if (GetInt(values, "AttackRange") is { } attackRange && attackRange != monster.AttackRange)
        {
            this._report.Changed(name, "AttackRange", monster.AttackRange, attackRange);
            monster.AttackRange = (byte)attackRange;
        }

        if (GetInt(values, "ViewRange") is { } viewRange && viewRange != monster.ViewRange)
        {
            this._report.Changed(name, "ViewRange", monster.ViewRange, viewRange);
            monster.ViewRange = (short)viewRange;
        }

        if (GetInt(values, "Attribute") is { } element && element != monster.Attribute)
        {
            this._report.Changed(name, "Attribute", monster.Attribute, element);
            monster.Attribute = (byte)element;
        }

        monster.MoveDelay = this.Delay(name, "MoveSpeed", GetInt(values, "MoveSpeed"), monster.MoveDelay, ms => TimeSpan.FromMilliseconds(ms));
        monster.AttackDelay = this.Delay(name, "AttackSpeed", GetInt(values, "AttackSpeed"), monster.AttackDelay, ms => TimeSpan.FromMilliseconds(ms));
        monster.RespawnDelay = this.Delay(name, "RegenTime", GetInt(values, "RegenTime"), monster.RespawnDelay, s => TimeSpan.FromSeconds(s));
    }

    private TimeSpan Delay(string name, string column, int? value, TimeSpan current, Func<int, TimeSpan> convert)
    {
        if (value is not { } v || convert(v) == current)
        {
            return current;
        }

        this._report.Changed(name, column, current, convert(v));
        return convert(v);
    }

    private AttributeDefinition Persistent(AttributeDefinition attribute)
        => this._configuration.Attributes.FirstOrDefault(a => a == attribute) ?? attribute;
}
