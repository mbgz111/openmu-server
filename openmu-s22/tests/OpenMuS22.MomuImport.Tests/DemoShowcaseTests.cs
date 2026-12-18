namespace OpenMuS22.MomuImport.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.Persistence.InMemory;
using NUnit.Framework;
using OpenMuS22.Configuration;
using Season6 = MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.DataInitialization;

/// <summary>Tests the showcase account on the full Season 6 data, as the demo mode creates it.</summary>
[TestFixture]
public class DemoShowcaseTests
{
    /// <summary>The Soul Master is there, in Lorencia, with the staff, the five set parts and the wings at +13.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task AddsTheSoulMasterWithItsEquipment()
    {
        var provider = new InMemoryPersistenceContextProvider();
        await new Season6(provider, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);

        await DemoShowcase.AddAsync(provider, NullLoggerFactory.Instance).ConfigureAwait(false);

        using var context = provider.CreateNewContext();
        var accounts = await context.GetAsync<Account>().ConfigureAwait(false);
        var account = accounts.Single(a => a.LoginName == DemoShowcase.AccountName);
        var character = account.Characters.Single();
        var items = character.Inventory!.Items.ToDictionary(i => i.ItemSlot, i => i);

        Assert.Multiple(() =>
        {
            Assert.That(character.Name, Is.EqualTo(DemoShowcase.CharacterName));
            Assert.That(character.CurrentMap!.Number, Is.EqualTo(0), "Lorencia");
            Assert.That(items.Keys, Is.EquivalentTo(new byte[] { 0, 2, 3, 4, 5, 6, 7 }));
            Assert.That(items.Values.Select(i => i.Level), Is.All.EqualTo(13));
            Assert.That((items[0].Definition!.Group, items[0].Definition!.Number), Is.EqualTo(((byte)5, (short)13)), "Platina Staff");
            Assert.That((items[7].Definition!.Group, items[7].Definition!.Number), Is.EqualTo(((byte)12, (short)4)), "Wings of Soul");
            Assert.That(items[3].Definition!.Number, Is.EqualTo(3), "Legendary Armor");
            Assert.That(character.LearnedSkills, Is.Not.Empty);
        });
    }
}
