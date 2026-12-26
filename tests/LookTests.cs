namespace AgentKeys.Tests;

using AgentKeys.Core;

public class LookTests
{
    [Theory]
    [InlineData("Maria Nowa", "MN")]
    [InlineData("żółw", "ŻÓ")]
    [InlineData("Łódź śpi", "ŁŚ")]
    [InlineData("🦊 Fox Bot", "FB")]
    [InlineData("🦊", "?")]
    [InlineData("👩‍💻 Dev", "DE")]
    [InlineData("Z\u0307uk", "Z\u0307U")]
    [InlineData("a", "A")]
    [InlineData("(beta) 2-go", "B2")]
    [InlineData("数据 分析", "数分")]
    [InlineData("", "?")]
    public void Initials(string name, string expected) => Assert.Equal(expected, KeyText.Initials(name));

    [Theory]
    [InlineData("🦊 Fox 🚀 Bot", "Fox Bot")]
    [InlineData("Zażółć ❤️ gęślą", "Zażółć gęślą")]
    [InlineData("🦊", "")]
    [InlineData("C++ & 50%", "C++ & 50%")]
    public void Emoji_leave_the_key_but_letters_stay(string name, string expected) => Assert.Equal(expected, KeyText.WithoutEmoji(name));

    [Theory]
    [InlineData("🦊", "🦊")]
    [InlineData("👩‍💻 🚀", "👩")]
    [InlineData("🦊 Fox", null)]
    [InlineData("***", null)]
    public void Only_emoji(string name, string? expected) => Assert.Equal(expected, KeyText.OnlyEmoji(name));

    [Theory]
    [InlineData("Anna")]
    [InlineData("Customer Support")]
    [InlineData("The agent that answers every customer question at night")]
    [InlineData("WWWWWWWWWWWWWWWWWWWWWWWW")]
    [InlineData("Zażółć gęślą jaźń i jeszcze trochę dłuższa nazwa")]
    [InlineData("👩‍💻👩‍💻👩‍💻👩‍💻👩‍💻👩‍💻👩‍💻👩‍💻👩‍💻👩‍💻👩‍💻👩‍💻👩‍💻👩‍💻")]
    public void Names_of_any_length_fit(string name)
    {
        foreach (var (width, max, min) in new[] { (74, 11, 8), (110, 16, 12), (135, 20, 14) })
        {
            var (text, size) = KeyText.Fit(name, width, max, min);
            Assert.InRange(size, min, max);
            Assert.True(KeyText.Width(text) * size <= width + 0.01, $"{text} at {size} px is wider than {width} px");
            Assert.True(text == name || text.EndsWith('…'));
            Assert.DoesNotContain('\uFFFD', text);
        }
    }

    [Fact]
    public void All_words_on_keys_are_uncut_in_both_languages()
    {
        foreach (var texts in new[] { Texts.English, Texts.Polish })
        {
            var words = Enum.GetValues<AgentStatus>().Select(texts.OnKey).Concat(Enum.GetValues<Problem>().Select(texts.OnKey));
            Assert.All(words, word => Assert.Equal(word, KeyText.Fit(word, 74, 11, 8).Text));
        }
    }

    [Fact]
    public void Colours_are_readable_and_stable()
    {
        Assert.All(Palette.Avatars, colour => Assert.True(Rgb.Contrast(colour, Palette.White) >= 4.5, colour.ToString()));
        Assert.All(Enum.GetValues<AgentStatus>(), status => Assert.True(Rgb.Contrast(Palette.Band(status), Palette.On(Palette.Band(status))) >= 4.5, status.ToString()));
        Assert.Equal(Palette.Avatar("agent-1"), Palette.Avatar("agent-1"));
        var used = Enumerable.Range(0, 300).Select(i => Palette.Avatar($"agent-{i}")).GroupBy(colour => colour).ToArray();
        Assert.Equal(Palette.Avatars.Count, used.Length);
        Assert.All(used, group => Assert.InRange(group.Count(), 10, 45));
    }

    [Theory]
    [InlineData("pl-PL", "Twój ruch")]
    [InlineData("pl", "Twój ruch")]
    [InlineData("en-US", "Your turn")]
    [InlineData("de-DE", "Your turn")]
    [InlineData(null, "Your turn")]
    public void Language(string? language, string expected) => Assert.Equal(expected, Texts.For(language).OnKey(AgentStatus.NeedsPerson));

    [Fact]
    public void Each_problem_has_its_own_message_in_both_languages()
    {
        foreach (var problem in Enum.GetValues<Problem>().Except([Problem.None, Problem.Checking]))
        {
            Assert.NotEqual(Texts.English.InOptions(problem), Texts.Polish.InOptions(problem));
            Assert.NotEqual("", Texts.English.OnKey(problem));
        }

        Assert.Null(Texts.English.InOptions(Problem.None));
    }

    [Theory]
    [InlineData("", false, null)]
    [InlineData("\"OpenBot\" ASN:0x0:\n    pid = 12 type=\"Foreground\" flavor=3 Version=\"0.95.0\" fileType=\"APPL\"", true, "0.95.0")]
    [InlineData("    pid = 12 Version=\"0.97.0-beta.1\"", true, "0.97.0")]
    [InlineData("    pid = 12 Version=[ NULL ]", true, null)]
    [InlineData(null, null, null)]
    public void App_info(string? output, bool? running, string? version) =>
        Assert.Equal(new AppState(running, version is null ? null : Version.Parse(version)), MacSystem.ParseAppInfo(output));

    [Fact]
    public void Folders_of_processes() =>
        Assert.Equal(["/Users/someone/OpenBot/Agents/agent-1", "/private/tmp"], MacSystem.ParseFolders("p1\nfcwd\nn/Users/someone/OpenBot/Agents/agent-1\np2\nfcwd\nn/private/tmp\n")!);

    [Theory]
    [InlineData(59, "<1m")]
    [InlineData(47 * 60, "47m")]
    [InlineData(3 * 3600, "3h")]
    [InlineData(50 * 3600, "2d")]
    public void Age(int seconds, string expected) => Assert.Equal(expected, Texts.Age(TimeSpan.FromSeconds(seconds)));
}
