using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace DxTools.Core;

public enum CaptionPlacementMode { Free, Inside, Outside }

public enum CaptionWindowMode { Normal, Maximized, Fullscreen }

public enum CaptionEdge { Top, Right, Bottom, Left }

public sealed record CaptionPlacement(CaptionPlacementMode Mode, CaptionEdge Edge, double X, double Y)
{
    [JsonIgnore]
    public bool IsValid => Enum.IsDefined(Mode) && Enum.IsDefined(Edge)
        && X is >= -32 and <= 32 && Y is >= -32 and <= 32;

    public static string WindowKey(string processPath, string className) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{processPath.ToUpperInvariant()}\0{className}")));

    public static string KeyForMode(string windowKey, CaptionWindowMode windowMode) => windowMode switch
    {
        // Keep existing saved positions as the normal-mode positions.
        CaptionWindowMode.Normal => windowKey,
        CaptionWindowMode.Maximized => windowKey + ":maximized",
        CaptionWindowMode.Fullscreen => windowKey + ":fullscreen",
        _ => throw new ArgumentOutOfRangeException(nameof(windowMode)),
    };
}
