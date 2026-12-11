using System.Text.Json;

namespace LeagueCompanion.Lcu;

internal static class LcuJson
{
    // Web defaults: camelCase names, case-insensitive matching. Unknown properties are ignored by
    // default, which is what keeps DTOs working when Riot adds fields in a patch.
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
