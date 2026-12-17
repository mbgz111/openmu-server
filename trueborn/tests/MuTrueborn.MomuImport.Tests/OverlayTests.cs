namespace MuTrueborn.MomuImport.Tests;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.InMemory;
using MuTrueborn.Configuration;
using NUnit.Framework;

/// <summary>Tests the overlay of a catalog on a small game configuration made for these tests.</summary>
[TestFixture]
public class OverlayTests
{
    private IContext _context = null!;
    private GameConfiguration _configuration = null!;

    /// <summary>Creates the configuration with two classes, a sword, a staff, a jewel and a monster.</summary>
    [SetUp]
    public void SetUp()
    {
        this._context = new InMemoryPersistenceContextProvider().CreateNewContext();
        this._configuration = this._context.CreateNew<GameConfiguration>();
        foreach (var number in new byte[] { 0, 2, 3, 12, 13 })
        {
            var characterClass = this._context.CreateNew<CharacterClass>();
            characterClass.Number = number;
            this._configuration.CharacterClasses.Add(characterClass);
        }

        this.Class(0).NextGenerationClass = this.Class(2);
        this.Class(2).NextGenerationClass = this.Class(3);
        this.Class(12).NextGenerationClass = this.Class(13);

        var sword = this.Item(0, 0);
        sword.Durability = 20;
        sword.BasePowerUpAttributes.Add(this.PowerUp(Stats.MinimumPhysBaseDmgByWeapon, 6));
        sword.QualifiedCharacters.Add(this.Class(12));
        sword.QualifiedCharacters.Add(this.Class(13));

        var staff = this.Item(5, 0);
        staff.Durability = 20;
        staff.BasePowerUpAttributes.Add(this.PowerUp(Stats.StaffRise, 3));

        this.Item(14, 13).Durability = 1;

        var monster = this._context.CreateNew<MonsterDefinition>();
        monster.Number = 0;
        monster.ObjectKind = NpcObjectKind.Monster;
        monster.RespawnDelay = TimeSpan.FromSeconds(10);
        var health = this._context.CreateNew<MonsterAttribute>();
        health.AttributeDefinition = Stats.MaximumHealth;
        health.Value = 100;
        monster.Attributes.Add(health);
        this._configuration.Monsters.Add(monster);
    }

    /// <summary>MOMU counts the class evolutions 1 to 5; MG has no second class, its third class is the second one of OpenMU.</summary>
    [Test]
    public void StagesMapToTheClassesOfOpenMu()
    {
        CharacterClass[] wizard = [this.Class(0), this.Class(2), this.Class(3)];
        CharacterClass[] gladiator = [this.Class(12), this.Class(13)];

        Assert.That(MomuOverlay.QualifiedClasses(wizard, 0), Is.Empty);
        Assert.That(MomuOverlay.QualifiedClasses(wizard, 1), Is.EqualTo(wizard));
        Assert.That(MomuOverlay.QualifiedClasses(wizard, 3), Is.EqualTo(new[] { this.Class(3) }));
        Assert.That(MomuOverlay.QualifiedClasses(wizard, 4), Is.Null);
        Assert.That(MomuOverlay.QualifiedClasses(gladiator, 1), Is.EqualTo(gladiator));
        Assert.That(MomuOverlay.QualifiedClasses(gladiator, 3), Is.EqualTo(new[] { this.Class(13) }));
    }

    /// <summary>Equipment and monsters take the values of the catalog over; other items stay as they are.</summary>
    [Test]
    public async Task EquipmentAndMonstersFollowTheCatalog()
    {
        var catalog = new Catalog();
        catalog.Items.Add(Entry(0, 0, ("DamageMin", "7"), ("RequireLevel", "50"), ("MG", "3")));
        catalog.Items.Add(Entry(5, 0, ("Durability", "0"), ("MagicDurability", "25"), ("MagicDamageRate", "8")));
        catalog.Items.Add(Entry(14, 13, ("Durability", "0")));
        catalog.Items.Add(Entry(0, 99));
        var monster = new MonsterEntry { Index = 0, Name = "Bull Fighter" };
        monster.Values["MaxLife"] = "112";
        monster.Values["RegenTime"] = "2";
        catalog.Monsters.Add(monster);

        var report = await new MomuOverlay(this._context, this._configuration).ApplyAsync(catalog);

        var sword = this.Item(0, 0, create: false);
        Assert.That(sword.BasePowerUpAttributes.Single().BaseValue, Is.EqualTo(7));
        Assert.That(sword.Requirements.Single(r => r.Attribute == Stats.Level).MinimumValue, Is.EqualTo(50));
        Assert.That(sword.QualifiedCharacters, Is.EquivalentTo(new[] { this.Class(13) }));

        var staff = this.Item(5, 0, create: false);
        Assert.That(staff.Durability, Is.EqualTo(25));
        Assert.That(staff.BasePowerUpAttributes.Single().BaseValue, Is.EqualTo(4));

        Assert.That(this.Item(14, 13, create: false).Durability, Is.EqualTo(1));

        var bull = this._configuration.Monsters.Single();
        Assert.That(bull.Attributes.Single().Value, Is.EqualTo(112));
        Assert.That(bull.RespawnDelay, Is.EqualTo(TimeSpan.FromSeconds(2)));

        Assert.That(report.Missing, Has.Count.EqualTo(1));
        Assert.That(report.LeftItems, Is.EqualTo(1));
        Assert.That((await new MomuOverlay(this._context, this._configuration).ApplyAsync(catalog)).Changes, Is.Empty, "a second run changes nothing");
    }

    /// <summary>The permanent spawns of a map follow the catalog; the spawns of invasions stay.</summary>
    [Test]
    public async Task PermanentSpawnsFollowTheCatalog()
    {
        var map = this._context.CreateNew<GameMapDefinition>();
        map.Number = 0;
        map.ExpMultiplier = 1;
        this._configuration.Maps.Add(map);
        var bull = this._configuration.Monsters.Single();
        foreach (var trigger in new[] { SpawnTrigger.Automatic, SpawnTrigger.AutomaticDuringEvent })
        {
            var area = this._context.CreateNew<MonsterSpawnArea>();
            area.MonsterDefinition = bull;
            area.SpawnTrigger = trigger;
            area.Quantity = 1;
            map.MonsterSpawns.Add(area);
        }

        var catalog = new Catalog();
        var spot = new SpawnEntry { Map = 0, Role = "SPOT", MonsterIndex = 0 };
        foreach (var (key, value) in new[] { ("BeginPosX", "198"), ("BeginPosY", "128"), ("EndPosX", "193"), ("EndPosY", "133"), ("Quantity", "8"), ("Direction", "-1") })
        {
            spot.Values[key] = value;
        }

        catalog.Spawns.Add(spot);

        await new MomuOverlay(this._context, this._configuration).ApplyAsync(catalog);

        var automatic = map.MonsterSpawns.Single(a => a.SpawnTrigger == SpawnTrigger.Automatic);
        Assert.That((automatic.X1, automatic.X2, automatic.Y1, automatic.Y2, automatic.Quantity), Is.EqualTo(((byte)193, (byte)198, (byte)128, (byte)133, (short)8)));
        Assert.That(automatic.Direction, Is.EqualTo(Direction.Undefined));
        Assert.That(map.MonsterSpawns.Count(a => a.SpawnTrigger == SpawnTrigger.AutomaticDuringEvent), Is.EqualTo(1));
        Assert.That(MapOverlay.ToDirection(3), Is.EqualTo(Direction.SouthEast));
    }

    /// <summary>A map with its own MOMU rule gets one group per row instead of the random group of OpenMU; money stays.</summary>
    [Test]
    public async Task DropRulesReplaceTheRandomGroups()
    {
        var map = this._context.CreateNew<GameMapDefinition>();
        map.Number = 0;
        this._configuration.Maps.Add(map);
        foreach (var type in new[] { SpecialItemType.Money, SpecialItemType.RandomItem })
        {
            var group = this._context.CreateNew<DropItemGroup>();
            group.ItemType = type;
            group.Chance = 0.3;
            map.DropItemGroups.Add(group);
        }

        var rule = new DropRule();
        rule.Values["MapNumber"] = "0";
        rule.Values["ApplyMapRate"] = "0";
        var row = new Dictionary<string, string> { ["Cat"] = "0", ["Index"] = "0", ["Level"] = "2", ["MonsterMinLevel"] = "2", ["MonsterMaxLevel"] = "19", ["DropRate"] = "2963", ["ExcOption"] = "1" };
        rule.Items.Add(row);
        var catalog = new Catalog();
        catalog.DropRules.Add(rule);

        await new MomuOverlay(this._context, this._configuration).ApplyAsync(catalog);
        var second = await new MomuOverlay(this._context, this._configuration).ApplyAsync(catalog);

        Assert.That(map.DropItemGroups.Select(g => g.ItemType), Is.EquivalentTo(new[] { SpecialItemType.Money, SpecialItemType.Excellent }));
        var momu = map.DropItemGroups.Single(g => g.ItemType == SpecialItemType.Excellent);
        Assert.That((momu.Chance, momu.ItemLevel, momu.MinimumMonsterLevel, momu.MaximumMonsterLevel), Is.EqualTo((0.002963, (byte?)2, (byte?)2, (byte?)19)));
        Assert.That(momu.PossibleItems.Single(), Is.SameAs(this.Item(0, 0, create: false)));
        Assert.That(second.Changes, Is.Empty);
    }

    private static ItemEntry Entry(int group, int number, params (string Column, string Value)[] values)
    {
        var entry = new ItemEntry { Group = group, Number = number, Name = $"{group}:{number}" };
        foreach (var (column, value) in values)
        {
            entry.Values[column] = value;
            if (column.Length == 2 && int.TryParse(value, out var stage))
            {
                entry.Classes[column] = stage;
            }
        }

        return entry;
    }

    private CharacterClass Class(byte number) => this._configuration.CharacterClasses.Single(c => c.Number == number);

    private ItemDefinition Item(byte group, short number, bool create = true)
    {
        if (!create)
        {
            return this._configuration.Items.Single(i => i.Group == group && i.Number == number);
        }

        var item = this._context.CreateNew<ItemDefinition>();
        item.Group = group;
        item.Number = number;
        this._configuration.Items.Add(item);
        return item;
    }

    private ItemBasePowerUpDefinition PowerUp(AttributeDefinition attribute, float value)
    {
        var powerUp = this._context.CreateNew<ItemBasePowerUpDefinition>();
        powerUp.TargetAttribute = attribute;
        powerUp.BaseValue = value;
        return powerUp;
    }
}
