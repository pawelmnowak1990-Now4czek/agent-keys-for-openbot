#nullable enable
namespace AgentKeys.Core;

public enum PickerTileKind
{
    /// <summary>One step back.</summary>
    Back,
    Agent,
    Automatic,
    Shape,
    Colour,

    /// <summary>There are no agents.</summary>
    NoAgents,
}

/// <summary>
/// One key of the "Avatars" folder. AgentId, Name and Character say which avatar to draw; no character means initials.
/// Label is the word on the band, Selected marks the present choice.
/// </summary>
public sealed record PickerTile(PickerTileKind Kind, string AgentId = "", string Name = "", Character? Character = null, string Label = "", bool Selected = false);

/// <summary>
/// The steps of the "Avatars" folder: agent, shape, colour, then the agents again. Each key has all its data in its name,
/// so a late press on an old key still does what the key showed.
/// </summary>
public sealed class AvatarPicker(KeypadEngine engine)
{
    /// <summary>The key that closes the folder. The Logi service has its own action and picture for it.</summary>
    public const string Exit = "exit";

    /// <summary>MX Creative Keypad has 9 keys. The first one on each page goes back.</summary>
    public const int KeysOnPage = 9;

    private const char Separator = '|'; // cannot be in an agent id
    private const string NoAgents = "none";

    private volatile Step _step = new(null, null);

    /// <summary>Back to the list of agents, for each time the folder opens.</summary>
    public void Reset() => this._step = new Step(null, null);

    /// <summary>The keys of the present step, page after page.</summary>
    public IReadOnlyList<string> Keys()
    {
        var step = this._step;
        var agents = engine.Agents.Select(entry => entry.Agent.Id).ToArray();
        if (step.AgentId is not { } id || !agents.Contains(id))
        {
            return Pages(Exit, agents.Length == 0 ? [NoAgents] : agents.Select(agent => Key("agent", agent)));
        }

        if (step.Shape is { } shape)
        {
            return Pages(Key("back", id, shape), Character.Colours.Select(colour => Key("colour", id, shape, colour)));
        }

        var present = (engine.CharacterOf(id).Character ?? Character.Queue[0]).Colour;
        return Pages(Key("back", id), Character.Shapes.Select(name => Key("shape", id, name, present)).Prepend(Key("auto", id)));
    }

    /// <summary>A press on a key of the folder.</summary>
    public void Press(string key)
    {
        switch (key.Split(Separator))
        {
            case ["agent", var id]:
                this._step = new Step(id, null);
                break;
            case ["back", _]:
                this.Reset();
                break;
            case ["back", var id, _]:
                this._step = new Step(id, null);
                break;
            case ["shape", var id, var shape, _]:
                this._step = new Step(id, shape);
                break;
            case ["colour", var id, var shape, var colour]:
                engine.Choose(id, new Character(shape, colour));
                this.Reset();
                break;
            case ["auto", var id]:
                engine.Choose(id, null);
                this.Reset();
                break;
            case [NoAgents]:
                engine.ShowOpenBot();
                break;
        }
    }

    /// <summary>What a key shows. Null for a key that is not from this folder.</summary>
    public PickerTile? Tile(string key, Texts texts)
    {
        var parts = key.Split(Separator);
        var id = parts.Length > 1 ? parts[1] : string.Empty;
        var name = engine.NameOf(id);
        var (present, chosen) = engine.CharacterOf(id);
        switch (parts)
        {
            case ["agent", _]:
                return new PickerTile(PickerTileKind.Agent, id, name, present);
            case ["back", ..]:
                return new PickerTile(PickerTileKind.Back, id, name, present, texts.Back);
            case ["auto", _]:
                return new PickerTile(PickerTileKind.Automatic, id, name, engine.AutomaticFor(id), texts.Automatic, !chosen);
            case ["shape", _, var shape, var colour]:
                return new PickerTile(PickerTileKind.Shape, id, string.Empty, new Character(shape, colour), texts.Shape(shape), chosen && present?.Shape == shape);
            case ["colour", _, var shape, var colour]:
                var character = new Character(shape, colour);
                return new PickerTile(PickerTileKind.Colour, id, engine.OtherAgentWith(character, id) ?? string.Empty, character, texts.Colour(colour), chosen && present == character);
            case [NoAgents]:
                return new PickerTile(PickerTileKind.NoAgents);
            default:
                return null;
        }
    }

    private static string Key(params string[] parts) => string.Join(Separator, parts);

    private static string[] Pages(string first, IEnumerable<string> keys) =>
        keys.Chunk(KeysOnPage - 1).SelectMany(page => page.Prepend(first)).ToArray();

    private sealed record Step(string? AgentId, string? Shape);
}
