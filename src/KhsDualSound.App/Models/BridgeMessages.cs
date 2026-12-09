using System.Text.Json;

namespace KhsDualSound.App.Models;

public sealed class BridgeRequest
{
    public string Id { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public JsonElement? Payload { get; set; }
}

public sealed class BridgeResponse
{
    public string Type { get; init; } = "response";
    public string Id { get; init; } = string.Empty;
    public bool Ok { get; init; }
    public object? Data { get; init; }
    public string? Error { get; init; }
}

public sealed class BridgeEvent
{
    public string Type { get; init; } = "event";
    public string Event { get; init; } = string.Empty;
    public object? Data { get; init; }
}
