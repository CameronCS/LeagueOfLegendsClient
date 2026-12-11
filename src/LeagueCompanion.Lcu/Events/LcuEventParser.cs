using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace LeagueCompanion.Lcu.Events;

internal static class LcuEventParser
{
    private const int WampEventOpcode = 8;

    /// <summary>
    /// Parses a WAMP event frame: <c>[8, "OnJsonApiEvent", { "uri", "eventType", "data" }]</c>.
    /// Returns false for anything else, including the empty acknowledgement sent after subscribing.
    /// </summary>
    public static bool TryParse(ReadOnlyMemory<byte> utf8Json, [NotNullWhen(true)] out LcuEvent? evt) =>
        TryParse(utf8Json, null, out evt);

    /// <summary>
    /// As above, but events whose URI <paramref name="wants"/> rejects are dropped before their data is copied.
    /// The client pushes a constant stream of events nobody here listens to; skipping them early is most of the saving.
    /// </summary>
    public static bool TryParse(ReadOnlyMemory<byte> utf8Json, Func<string, bool>? wants, [NotNullWhen(true)] out LcuEvent? evt)
    {
        evt = null;
        if (utf8Json.IsEmpty)
            return false;

        try
        {
            using var doc = JsonDocument.Parse(utf8Json);
            var root = doc.RootElement;

            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() < 3)
                return false;
            if (root[0].ValueKind != JsonValueKind.Number
                || !root[0].TryGetInt32(out var opcode) || opcode != WampEventOpcode)
                return false;

            var payload = root[2];
            if (payload.ValueKind != JsonValueKind.Object
                || !payload.TryGetProperty("uri", out var uri) || uri.ValueKind != JsonValueKind.String)
                return false;

            var uriText = uri.GetString()!;
            if (wants is not null && !wants(uriText))
                return false;

            var eventType = payload.TryGetProperty("eventType", out var type) && type.ValueKind == JsonValueKind.String
                ? type.GetString()!
                : string.Empty;

            // Clone because the source buffer is reused for the next frame.
            var data = payload.TryGetProperty("data", out var d) ? d.Clone() : default;

            evt = new LcuEvent(uriText, eventType, data);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
