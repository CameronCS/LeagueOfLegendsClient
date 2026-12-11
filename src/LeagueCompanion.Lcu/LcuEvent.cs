using System.Text.Json;

namespace LeagueCompanion.Lcu;

/// <summary>One <c>OnJsonApiEvent</c> pushed by the client over the WebSocket.</summary>
/// <param name="Uri">The resource that changed, e.g. <c>/lol-gameflow/v1/gameflow-phase</c>.</param>
/// <param name="EventType">Usually <c>Create</c>, <c>Update</c> or <c>Delete</c>.</param>
/// <param name="Data">The resource's new value. <see cref="JsonValueKind.Undefined"/> if the event had none.</param>
public sealed record LcuEvent(string Uri, string EventType, JsonElement Data);
