using LeagueCompanion.Core.ChampSelect;

namespace LeagueCompanion.Tests.Core;

public class SpellSlotsTests
{
    private const long Flash = 4, Ignite = 14, Heal = 7, Teleport = 12;

    [Theory]
    [InlineData(1, Teleport, Teleport, Flash)] // new spell on D, F kept
    [InlineData(2, Teleport, Ignite, Teleport)] // new spell on F, D kept
    [InlineData(1, Flash, Flash, Ignite)] // F's spell picked for D: they swap
    [InlineData(2, Ignite, Flash, Ignite)] // D's spell picked for F: they swap
    [InlineData(1, Ignite, Ignite, Flash)] // already there: unchanged
    public void Pick(int slot, long spell, long expectedFirst, long expectedSecond)
    {
        // Ignite on D, Flash on F.
        Assert.Equal((expectedFirst, expectedSecond), SpellSlots.Pick(Ignite, Flash, slot, spell));
    }

    [Fact]
    public void Pick_NeverLeavesTheSameSpellTwice()
    {
        foreach (var slot in new[] { 1, 2 })
        foreach (var spell in new[] { Flash, Ignite, Heal, Teleport })
        {
            var (first, second) = SpellSlots.Pick(Ignite, Flash, slot, spell);
            Assert.NotEqual(first, second);
        }
    }
}
