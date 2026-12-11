namespace LeagueCompanion.Core.ChampSelect;

public static class SpellSlots
{
    /// <summary>
    /// My spells after putting <paramref name="spell"/> in <paramref name="slot"/> (1 = D, 2 = F). If it's
    /// already in the other slot, the two swap, like the official client.
    /// </summary>
    public static (long First, long Second) Pick(long first, long second, int slot, long spell) =>
        slot == 1
            ? (spell, spell == second ? first : second)
            : (spell == first ? second : first, spell);
}
