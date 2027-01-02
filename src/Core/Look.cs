#nullable enable
namespace AgentKeys.Core;

using System.Globalization;
using System.Text;

public readonly record struct Rgb(int R, int G, int B)
{
    public double Luminance
    {
        get
        {
            static double Channel(int value) => value / 255.0 is var c && c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            return (0.2126 * Channel(this.R)) + (0.7152 * Channel(this.G)) + (0.0722 * Channel(this.B));
        }
    }

    /// <summary>Contrast as in WCAG 2: 1 to 21.</summary>
    public static double Contrast(Rgb a, Rgb b) =>
        (Math.Max(a.Luminance, b.Luminance) + 0.05) / (Math.Min(a.Luminance, b.Luminance) + 0.05);
}

public static class Palette
{
    public static readonly Rgb Black = new(0, 0, 0);
    public static readonly Rgb White = new(255, 255, 255);
    public static readonly Rgb Ink = new(17, 17, 17);
    public static readonly Rgb Slate = new(44, 44, 44);
    public static readonly Rgb Grey = new(88, 96, 110);
    public static readonly Rgb Blue = new(24, 98, 214);
    public static readonly Rgb Amber = new(245, 166, 35);
    public static readonly Rgb Red = new(196, 30, 42);
    public static readonly Rgb Green = new(24, 120, 62);

    /// <summary>Circles for the initials, for the agents after the last character. White letters are readable on each of them.</summary>
    public static readonly IReadOnlyList<Rgb> Avatars =
    [
        new(190, 54, 60), new(176, 82, 20), new(140, 98, 8), new(88, 116, 20), new(28, 126, 62), new(10, 122, 112),
        new(12, 114, 150), new(44, 100, 200), new(92, 84, 208), new(134, 70, 196), new(170, 56, 160), new(186, 50, 108),
    ];

    public static Rgb Band(AgentStatus status) => status switch
    {
        AgentStatus.Ready => Slate,
        AgentStatus.Working => Blue,
        AgentStatus.NeedsPerson => Amber,
        AgentStatus.NoAnswer => Red,
        _ => Grey,
    };

    public static Rgb On(Rgb background) => background == Amber || background == White ? Ink : White;

    /// <summary>The same id always gives the same colour, on every computer (FNV-1a).</summary>
    public static Rgb Avatar(string agentId)
    {
        var hash = 2166136261u;
        foreach (var value in Encoding.UTF8.GetBytes(agentId))
        {
            hash = (hash ^ value) * 16777619u;
        }

        return Avatars[(int)((hash ^ (hash >> 16)) % (uint)Avatars.Count)];
    }
}

/// <summary>Names on a small key: how wide they are, how big the letters can be, where to cut.</summary>
public static class KeyText
{
    /// <summary>The largest font (at most <paramref name="max"/>) that fits, and the text, cut with "…" when even <paramref name="min"/> does not fit.</summary>
    public static (string Text, int Size) Fit(string text, int width, int max, int min)
    {
        var size = (int)Math.Min(max, width / Math.Max(Width(text), 0.01));
        if (size >= min)
        {
            return (text, size);
        }

        var room = (width / (double)min) - Width("…");
        var cut = new StringBuilder();
        foreach (var element in Elements(text))
        {
            room -= Width(element);
            if (room < 0)
            {
                break;
            }

            cut.Append(element);
        }

        return (cut.ToString().TrimEnd() + "…", min);
    }

    /// <summary>Width of a line in units of the font size. A little more than the real width.</summary>
    public static double Width(string text) => Elements(text).Sum(ElementWidth);

    /// <summary>First letters of the first two words, or the first two letters. "?" for a name without letters and digits.</summary>
    public static string Initials(string name)
    {
        var words = name.Split([' ', '-', '_', '.', '/', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            .Select(word => Elements(word).Where(element => Rune.IsLetterOrDigit(element.EnumerateRunes().First())).ToArray())
            .Where(word => word.Length > 0).ToArray();
        var letters = words.Length >= 2 ? words[0][0] + words[1][0] : words.Length == 1 ? string.Concat(words[0].Take(2)) : "?";
        return letters.ToUpperInvariant();
    }

    /// <summary>The name without emoji: next to letters, a key draws them as empty boxes. Empty for a name with only emoji.</summary>
    public static string WithoutEmoji(string name) =>
        string.Join(' ', string.Concat(Elements(name).Where(element => !IsEmoji(element))).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A key leaves out the emoji of this text. At the start of a question one is only for the looks; else it can be what the text says, as in "backup: ✅, public: ❌".</summary>
    public static bool LosesEmoji(string? text, bool atStartIsFine = false) =>
        text is not null && Elements(text).SkipWhile(element => atStartIsFine && (IsEmoji(element) || string.IsNullOrWhiteSpace(element))).Any(IsEmoji);

    /// <summary>For a name with only emoji: the first one, without its joined parts, which a key cannot draw. Null for other names.</summary>
    public static string? OnlyEmoji(string name) =>
        name.Length > 0 && WithoutEmoji(name).Length == 0 ? name.TrimStart().EnumerateRunes().First().ToString() : null;

    /// <summary>A text for a key: without emoji and marks that nobody sees, with single spaces. Lines stay.</summary>
    public static string Readable(string text) =>
        string.Join('\n', text.ReplaceLineEndings("\n").Split('\n').Select(line => WithoutEmoji(string.Concat(line.Where(letter => char.IsWhiteSpace(letter) || !IsHidden(letter))).Replace('\t', ' '))).Where(line => line.Length > 0));

    /// <summary>
    /// False when a key would show less than the text has, or in another order: emoji, control characters, marks that hide
    /// or turn letters, and Hebrew and Arabic letters.
    /// </summary>
    public static bool CanShowAll(string text) =>
        text.All(letter => letter is '\n' or '\r' or '\t' || (!IsHidden(letter) && !IsRightToLeft(letter))) && !Elements(text).Any(IsEmoji);

    /// <summary>Lines of at most this width, in units of the font size. No letter is lost: a long word goes on in the next line.</summary>
    public static IReadOnlyList<string> Wrap(string text, double width)
    {
        var lines = new List<string>();
        foreach (var part in text.ReplaceLineEndings("\n").Replace("\t", "    ").Split('\n'))
        {
            var line = new List<string>();
            foreach (var element in Elements(part))
            {
                if (line.Count > 0 && line.Sum(ElementWidth) + ElementWidth(element) > width)
                {
                    if (element == " ")
                    {
                        lines.Add(string.Concat(line));
                        line.Clear();
                        continue;
                    }

                    var space = line.LastIndexOf(" ");
                    var end = space > 0 ? space : line.Count;
                    lines.Add(string.Concat(line.Take(end)));
                    line.RemoveRange(0, Math.Min(space > 0 ? end + 1 : end, line.Count));
                }

                line.Add(element);
            }

            if (line.Count > 0)
            {
                lines.Add(string.Concat(line));
            }
        }

        return lines;
    }

    private static bool IsRightToLeft(char letter) => letter is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFF';

    private static bool IsHidden(char letter) =>
        char.GetUnicodeCategory(letter) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;

    private static bool IsEmoji(string element) =>
        element.EnumerateRunes().Any(rune => rune.Value is 0xFE0F or 0x20E3 or >= 0x1F000 and < 0x20000 || Rune.GetUnicodeCategory(rune) == UnicodeCategory.OtherSymbol);

    private static IEnumerable<string> Elements(string text)
    {
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            yield return elements.GetTextElement();
        }
    }

    private static double ElementWidth(string element)
    {
        var rune = element.EnumerateRunes().First();
        if (rune.Value >= 0x1100 && (rune.Value < 0x2000 || rune.Value > 0x2E7F))
        {
            return 1.15; // Chinese, Japanese, Korean, emoji
        }

        return (char)rune.Value switch
        {
            'i' or 'l' or 'j' or 'I' or '.' or ',' or ':' or ';' or '\'' or '|' or '!' or ' ' or 'í' or 'ì' => 0.30,
            'f' or 't' or 'r' or '(' or ')' or '-' or '/' or 'ł' => 0.41,
            'm' or 'w' or 'M' or 'W' or '@' or '%' or '…' or '—' => 1.02,
            _ => Rune.IsUpper(rune) ? 0.75 : 0.575,
        };
    }
}
