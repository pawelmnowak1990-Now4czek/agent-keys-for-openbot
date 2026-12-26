#nullable enable
namespace AgentKeys.Core;

/// <summary>One of the 80 avatars: a shape and a colour. The pictures are in assets/avatars.</summary>
public sealed record Character(string Shape, string Colour)
{
    /// <summary>The rows of the picture files. The names are saved in agents.json, so do not change them.</summary>
    public static readonly IReadOnlyList<string> Shapes = ["capsule", "cloud", "diamond", "triangle", "circle", "square", "hexagon", "pentagon", "pebble", "squircle"];

    /// <summary>The columns of the picture files. The names are saved in agents.json, so do not change them.</summary>
    public static readonly IReadOnlyList<string> Colours = ["violet", "green", "orange", "blue", "red", "pink", "turquoise", "amber"];

    /// <summary>All characters, each one once. The next one always has another shape and another colour.</summary>
    public static readonly IReadOnlyList<Character> Queue =
        Enumerable.Range(0, Shapes.Count * Colours.Count).Select(i => new Character(Shapes[i % Shapes.Count], Colours[(i + (i / 40)) % Colours.Count])).ToArray();

    public int Row => Shapes.IndexOf(this.Shape);

    public int Column => Colours.IndexOf(this.Colour);

    public override string ToString() => $"{this.Shape}-{this.Colour}";

    /// <summary>Reads "capsule-violet". Null for a name that this version does not know.</summary>
    public static Character? Parse(string? text) => Queue.FirstOrDefault(character => character.ToString() == text);
}

internal static class ListSearch
{
    public static int IndexOf(this IReadOnlyList<string> list, string value)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == value)
            {
                return i;
            }
        }

        return -1;
    }
}
