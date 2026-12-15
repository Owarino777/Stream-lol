using System.Text.Json.Serialization;

namespace LoLWatch.Core.Application;

public sealed record CameraRequest(string Action,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Player = null)
{
    [JsonIgnore]
    public bool IsValid => Action switch
    {
        "follow" => Player is >= 1 and <= 10,
        "mode" or "attach" or "pause" or "back" or "forward" or "faster" or "slower"
            or "interface" or "scoreboard" or "minimap" or "healthbars" or "fog" => Player is null,
        _ => false
    };
}

public sealed record CameraStatus(bool Available, string Message, string?[]? Players);
