namespace MuTrueborn.MomuImport.Tests;

using System.Xml.Linq;
using MuTrueborn.MomuImport.Parsing;
using NUnit.Framework;

/// <summary>Tests the readers of the MOMU file formats with small samples written for these tests.</summary>
[TestFixture]
public class ParserTests
{
    private const string ItemSample = """
        <ItemList>
          <Section Index="0" Name="Swords">
            <Item Index="0" Slot="-1" Name="Test Sword S20" DamageMin="10" Drop="0" DW="0" DK="1" GL="2">
              <Classic Slot="0" Name="Test Sword" DamageMin="6" Drop="1" DK="1" />
            </Item>
            <Item Index="1">
              <Classic Slot="0" Name="Classic Only" Drop="1" DK="1" />
            </Item>
            <Item Index="2" Slot="0" Name="Season 20 Only" DK="3" />
          </Section>
          <Section Index="15" Name="Pentagrams">
            <Item Index="100" WebzenIndex="200" Slot="236" Name="Pentagram" DW="1" />
          </Section>
        </ItemList>
        """;

    /// <summary>With the Season 20 lines enabled, the MOMU rules for Slot and Drop apply.</summary>
    [Test]
    public void Season20LineKeepsClassicSlotAndDrop()
    {
        var items = ItemXmlParser.Parse(XDocument.Parse(ItemSample), true, []);
        var sword = items.Single(i => i.Group == 0 && i.Number == 0);

        Assert.That(sword.Source, Is.EqualTo("Season20"));
        Assert.That(sword.Name, Is.EqualTo("Test Sword S20"));
        Assert.That(sword.Values["DamageMin"], Is.EqualTo("10"));
        Assert.That(sword.Values["Slot"], Is.EqualTo("0"));
        Assert.That(sword.Values["Drop"], Is.EqualTo("1"));
        Assert.That(sword.Classes, Is.EquivalentTo(new Dictionary<string, int> { ["DK"] = 1, ["GL"] = 2 }));
        Assert.That(items, Has.Count.EqualTo(4));
    }

    /// <summary>With the Season 20 lines disabled, only the Classic lines and the always loaded items remain.</summary>
    [Test]
    public void ClassicModeUsesClassicLinesAndAlwaysLoadedItems()
    {
        var items = ItemXmlParser.Parse(XDocument.Parse(ItemSample), false, []);

        Assert.That(items.Select(i => (i.Group, i.Number)), Is.EquivalentTo(new[] { (0, 0), (0, 1), (15, 100) }));
        Assert.That(items.Single(i => i.Number == 0).Values["DamageMin"], Is.EqualTo("6"));

        var pentagram = items.Single(i => i.Group == 15);
        Assert.That(pentagram.Source, Is.EqualTo("Season20"));
        Assert.That(pentagram.WebzenNumber, Is.EqualTo(200));
    }

    /// <summary>Quoted names with spaces and trailing comments are read as one value.</summary>
    [Test]
    public void MonsterTextKeepsQuotedNames()
    {
        var lines = new[]
        {
            "//Index Rate Name Level",
            "3       1       \"Spider                        \" 2       34          0       5       8       2           0           9           2           2           0           1           5           400         1800        2           2       120         20          6           0       0       0       0   0 // comment",
        };

        var warnings = new List<string>();
        var monster = MonsterParser.ParseText(lines, "Monster.txt", warnings).Single();

        Assert.That(warnings, Is.Empty);
        Assert.That(monster.Index, Is.EqualTo(3));
        Assert.That(monster.Name, Is.EqualTo("Spider"));
        Assert.That(monster.Values["MaxLife"], Is.EqualTo("34"));
        Assert.That(monster.Values["RegenTime"], Is.EqualTo("2"));
    }

    /// <summary>A row with fewer values than columns is reported, not guessed.</summary>
    [Test]
    public void ShortRowIsReported()
    {
        var warnings = new List<string>();
        var rows = TextTable.Read(["//Index A B", "1 2"], null, warnings, "test.txt");

        Assert.That(rows, Is.Empty);
        Assert.That(warnings, Has.Count.EqualTo(1));
    }

    /// <summary>The map number comes from the file name and every root child is a role.</summary>
    [Test]
    public void SpawnFileReadsRolesAndMap()
    {
        const string xml = """
            <MonsterSetBase>
              <NPC><Config Class="226" Range="0" PositionX="122" PositionY="110" Direction="3" /></NPC>
              <SPOT><Config Class="4" Range="6" BeginPosX="80" BeginPosY="131" EndPosX="87" EndPosY="138" Quantity="3" /></SPOT>
            </MonsterSetBase>
            """;

        var spawns = SpawnParser.Parse(XDocument.Parse(xml), "000 - Lorencia~MOMU Roaming.xml", []);

        Assert.That(spawns.Select(s => (s.Map, s.Role, s.MonsterIndex)), Is.EqualTo(new[] { (0, "NPC", 226), (0, "SPOT", 4) }));
        Assert.That(spawns[1].Values["Quantity"], Is.EqualTo("3"));
    }

    /// <summary>The drop rules keep their attributes and items.</summary>
    [Test]
    public void DropRulesAreRead()
    {
        const string xml = """
            <ItemDrop>
              <RuleDrop MapNumber="-1" ApplyMapRate="1">
                <Item Cat="14" Index="13" DropRate="1" />
              </RuleDrop>
            </ItemDrop>
            """;

        var rule = ItemDropParser.Parse(XDocument.Parse(xml)).Single();

        Assert.That(rule.Values["MapNumber"], Is.EqualTo("-1"));
        Assert.That(rule.Items.Single()["Index"], Is.EqualTo("13"));
    }
}
