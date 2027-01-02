namespace AgentKeys.Tests;

using System.Text.Json;

using AgentKeys.Core;

public class PageTests
{
    private static object Approval(string id = "r1", string? command = "npm install", string? cwd = "/Users/ada/site", string? reason = "Needs the library", object? permissions = null, string? grantRoot = null) =>
        new { requestId = id, agentId = "a", threadId = "t", turnId = "u", kind = "command", command, cwd, reason, grantRoot, permissions };

    private static object Question(string id = "q1", object? options = null, bool multiSelect = false, int questions = 1) => new
    {
        requestId = id,
        requiresOpenBot = false,
        questions = Enumerable.Range(0, questions).Select(i => new { id = "build" + i, header = "Build", question = "Which build?", options = options ?? new[] { new { label = "✅ Debug", description = "For the testers" }, new { label = "Release", description = "" } }, multiSelect }),
    };

    private static PendingRequest Parse(object pending) =>
        PendingRequest.Parse("a", JsonSerializer.SerializeToElement(pending))[0];

    /// <summary>The page of agent "a" with these requests, old enough for a press.</summary>
    private static async Task<(Rig Rig, AgentPage Page)> OpenAsync(object pending)
    {
        var rig = new Rig();
        await rig.Mock.SetStatusAsync("a", "Ada", "needs-person", "2030-01-01T11:46:00.000Z");
        await rig.Mock.PostAsync("/mock/pending", new { a = pending });
        await rig.CheckAsync(0);
        var page = new AgentPage(rig.Engine, () => rig.Now);
        await page.PressAsync("agent|a");
        rig.Now += TimeSpan.FromSeconds(2);
        return (rig, page);
    }

    private static string? Find(AgentPage page, string start) => page.Keys().FirstOrDefault(key => key.StartsWith(start + "|", StringComparison.Ordinal));

    private static async Task<string[]> SentAsync(Rig rig) =>
        (await rig.Mock.RequestsAsync()).Where(request => request.GetProperty("method").GetString() == "POST")
        .Select(request => $"{request.GetProperty("path").GetString()} {request.GetProperty("body").GetString()}").ToArray();

    private static string Words(AgentPage page, Texts texts) =>
        string.Join('\n', page.Keys().Where(key => key.StartsWith("text|", StringComparison.Ordinal)).SelectMany(key => page.Tile(key, texts)!.Lines!).Select(line => line.Text).Where(text => text.Length > 0));

    /// <summary>As the real questions of agents: short labels, and a description that does not fit on a key.</summary>
    private static readonly object LongChoices = new { prompts = new[] { Question(options: new[]
    {
        new { label = "Jezioro i góry", description = "Spokojniej, chłodniej i bliżej natury. Dwa noclegi nad Balatonem, potem tydzień w okolicy Bledu, krótsze przejazdy i mniej plażowania z dziećmi." },
        new { label = "Morze", description = "Krótki opis" },
    }) } };

    /// <summary>The keypad asks for the pictures of all keys.</summary>
    private static void Draw(AgentPage page)
    {
        foreach (var key in page.Keys())
        {
            page.Shown(key, page.Tile(key, Texts.English)!);
        }
    }

    [Fact]
    public async Task Long_choice_goes_only_one_second_after_all_its_words_were_on_the_keypad()
    {
        var (rig, page) = await OpenAsync(LongChoices);
        using var _ = rig;
        await page.PressAsync(Find(page, "pick")!);
        var send = Find(page, "send")!;
        rig.Now += TimeSpan.FromSeconds(5);
        await page.PressAsync(send);
        var full = page.Keys().Where(key => key.StartsWith("full|", StringComparison.Ordinal)).ToArray();
        Assert.True(full.Length > 1);
        page.Shown(full[0], page.Tile(full[0], Texts.English)!);
        Assert.Equal(full[1..], page.Unseen());
        rig.Now += TimeSpan.FromSeconds(5);
        await page.PressAsync(send);
        Draw(page);
        await page.PressAsync(send);
        Assert.Empty(await SentAsync(rig));
        rig.Now += TimeSpan.FromSeconds(1);
        await page.PressAsync(send);
        Assert.Single(await SentAsync(rig));
    }

    [Fact]
    public async Task Empty_picture_while_the_access_is_away_does_not_count_as_read()
    {
        var (rig, page) = await OpenAsync(LongChoices);
        using var _ = rig;
        await page.PressAsync(Find(page, "pick")!);
        var (send, full) = (Find(page, "send")!, page.Keys().Where(key => key.StartsWith("full|", StringComparison.Ordinal)).ToArray());
        rig.Engine.View("a");
        await rig.Mock.PostAsync("/mock/agents", new[] { new { id = "a", name = "Ada", status = "needs-person", access = "view" } });
        await rig.CheckAsync();
        foreach (var key in full)
        {
            Assert.Equal(PageTileKind.Empty, page.Tile(key, Texts.English)!.Kind);
            page.Shown(key, page.Tile(key, Texts.English)!);
        }

        await rig.Mock.PostAsync("/mock/agents", new[] { new { id = "a", name = "Ada", status = "needs-person", access = "full" } });
        await rig.CheckAsync(5);
        await page.PressAsync(send);
        Assert.Empty(await SentAsync(rig));
        Draw(page);
        rig.Now += TimeSpan.FromSeconds(2);
        await page.PressAsync(send);
        Assert.Single(await SentAsync(rig));
    }

    [Fact]
    public async Task Keys_from_an_earlier_look_at_a_choice_do_nothing()
    {
        var (rig, page) = await OpenAsync(LongChoices);
        using var _ = rig;
        var picks = page.Keys().Where(key => key.StartsWith("pick|", StringComparison.Ordinal)).ToArray();
        await page.PressAsync(picks[0]);
        var (send, full) = (Find(page, "send")!, Find(page, "full")!);
        await page.PressAsync(picks[1]); // late, from the page before
        Assert.Equal(send, Find(page, "send"));
        await page.PressAsync(Find(page, "unpick")!);
        await page.PressAsync(Find(page, "pick")!);
        Draw(page);
        rig.Now += TimeSpan.FromSeconds(2);
        Assert.NotEqual(send, Find(page, "send"));
        await page.PressAsync(send);
        Assert.Empty(await SentAsync(rig));
        Assert.Equal(PageTileKind.Empty, page.Tile(full, Texts.English)!.Kind);
    }

    [Fact]
    public async Task Long_choice_is_read_in_full_first_and_goes_only_with_the_second_key()
    {
        var (rig, page) = await OpenAsync(LongChoices);
        using var _ = rig;
        Assert.Null(Find(page, "choice"));
        var picks = page.Keys().Where(key => key.StartsWith("pick|", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, picks.Length);
        Assert.Equal("…", page.Tile(picks[0], Texts.Polish)!.Lines![^1].Text);
        Assert.DoesNotContain("…", page.Tile(picks[1], Texts.Polish)!.Lines!.Select(line => line.Text));

        // The first key sends nothing, also when it is pressed twice: "Send" can be at the same place.
        await page.PressAsync(picks[0]);
        Draw(page);
        var send = Find(page, "send")!;
        Assert.Equal("Wyślij", page.Tile(send, Texts.Polish)!.Label);
        await page.PressAsync(send);
        Assert.Empty(await SentAsync(rig));

        // All words of the choice are on the keys.
        var words = string.Join(' ', page.Keys().Where(key => key.StartsWith("full|", StringComparison.Ordinal)).SelectMany(key => page.Tile(key, Texts.Polish)!.Lines!).Select(line => line.Text));
        Assert.Equal("Jezioro i góry Spokojniej, chłodniej i bliżej natury. Dwa noclegi nad Balatonem, potem tydzień w okolicy Bledu, krótsze przejazdy i mniej plażowania z dziećmi.", words);

        // Back, the other choice, and a press on the old "Send" does nothing.
        await page.PressAsync(Find(page, "unpick")!);
        await page.PressAsync(page.Keys().Last(key => key.StartsWith("pick|", StringComparison.Ordinal)));
        Draw(page);
        rig.Now += TimeSpan.FromSeconds(2);
        await page.PressAsync(send);
        Assert.Empty(await SentAsync(rig));
        var other = Find(page, "send")!;
        await Task.WhenAll(page.PressAsync(other), page.PressAsync(other));
        Assert.Equal(["/v1/agents/a/prompts/q1/answer {\"answers\":{\"build0\":[\"Morze\"]}}"], await SentAsync(rig));
        Assert.Equal("Sent", page.Tile(Find(page, "note")!, Texts.English)!.Lines![0].Text);
    }

    [Fact]
    public async Task Words_that_have_no_room_on_the_choice_are_on_the_keys_before_it_goes()
    {
        var (rig, page) = await OpenAsync(new { prompts = new[] { Question(options: new[] { new { label = "one two three four five six seven eight nine ten eleven twelve", description = "It also deletes the backup" } }) } });
        using var _ = rig;
        Assert.Null(Find(page, "choice"));
        Assert.Null(Find(page, "send"));
        await page.PressAsync(Find(page, "pick")!);
        Assert.Contains("It also deletes the backup", string.Join(' ', page.Keys().Where(key => key.StartsWith("full|", StringComparison.Ordinal)).SelectMany(key => page.Tile(key, Texts.English)!.Lines!).Select(line => line.Text)));
        Assert.NotNull(Find(page, "send"));
    }

    [Fact]
    public async Task Another_question_takes_the_picked_choice_away()
    {
        var (rig, page) = await OpenAsync(LongChoices);
        using var _ = rig;
        await page.PressAsync(Find(page, "pick")!);
        Draw(page);
        var send = Find(page, "send")!;
        rig.Now += TimeSpan.FromSeconds(2);
        await rig.Mock.PostAsync("/mock/pending", new { a = new { prompts = new[] { Question("q2") } } });
        await page.RefreshAsync();
        rig.Now += TimeSpan.FromSeconds(2);
        Assert.Null(Find(page, "send"));
        await page.PressAsync(send);
        await page.PressAsync(send.Replace("send", "choice"));
        Assert.Empty(await SentAsync(rig));
    }

    [Fact]
    public async Task Approval_shows_all_words_and_one_press_sends_one_answer()
    {
        var (rig, page) = await OpenAsync(new { approvals = new[] { Approval() } });
        using var _ = rig;
        Assert.Equal(["back", "chat", "text", "text", "text", "yes", "no", "empty"], page.Keys().Select(key => key.Split('|')[0]));
        Assert.Equal("Command npm install In folder /Users/ada/ site Why Needs the library", Words(page, Texts.English).Replace('\n', ' '));
        Assert.Equal(TextSize.Large, page.Tile(Find(page, "text")!, Texts.English)!.Size);
        var yes = Find(page, "yes")!;
        Assert.Equal("Approve", page.Tile(yes, Texts.English)!.Label);
        await Task.WhenAll(page.PressAsync(yes), page.PressAsync(yes), page.PressAsync(Find(page, "no") ?? yes));
        Assert.Equal(["/v1/agents/a/approvals/r1/respond {\"decision\":\"accept\"}"], await SentAsync(rig));
        Assert.Null(Find(page, "yes"));
        Assert.Equal("Sent", page.Tile(Find(page, "note")!, Texts.English)!.Lines![0].Text);
        rig.Now += TimeSpan.FromSeconds(4);
        await page.RefreshAsync();
        Assert.NotNull(Find(page, "time"));
        await page.PressAsync(yes);
        Assert.Single(await SentAsync(rig));
        Assert.DoesNotContain(rig.Log, line => line.Contains("npm") || line.Contains("Ada"));
    }

    [Fact]
    public async Task Decline_sends_decline_and_the_next_request_comes()
    {
        var (rig, page) = await OpenAsync(new { approvals = new[] { Approval(), Approval("r2", "rm -rf build") } });
        using var _ = rig;
        Assert.StartsWith("1 / 2\n", Words(page, Texts.English));
        var oldYes = Find(page, "yes")!;
        await page.PressAsync(Find(page, "no")!);
        Assert.Contains("rm -rf build", Words(page, Texts.English));

        // A press meant for the first request does nothing to the second, and neither does a press in the first second.
        await page.PressAsync(oldYes);
        await page.PressAsync(Find(page, "yes")!);
        Assert.Equal(["/v1/agents/a/approvals/r1/respond {\"decision\":\"decline\"}"], await SentAsync(rig));
        rig.Now += TimeSpan.FromSeconds(1.1);
        await page.PressAsync(Find(page, "yes")!);
        Assert.Equal("/v1/agents/a/approvals/r2/respond {\"decision\":\"accept\"}", (await SentAsync(rig))[1]);
    }

    [Fact]
    public async Task Question_sends_the_label_as_OpenBot_wrote_it()
    {
        var (rig, page) = await OpenAsync(new { prompts = new[] { Question() } });
        using var _ = rig;
        var first = page.Tile(Find(page, "choice")!, Texts.English)!;
        Assert.Equal(("Debug", "For the testers", "Answer 1"), (first.Lines![0].Text, string.Join(' ', first.Lines.Skip(1).Select(line => line.Text)), first.Label));
        Assert.Equal("Build Which build?", Words(page, Texts.English).Replace('\n', ' '));
        await page.PressAsync(Find(page, "choice")!);
        var body = (await SentAsync(rig)).Single().Split(' ', 2);
        Assert.Equal("/v1/agents/a/prompts/q1/answer", body[0]);
        Assert.Equal("✅ Debug", JsonDocument.Parse(body[1]).RootElement.GetProperty("answers").GetProperty("build0")[0].GetString());
    }

    [Fact]
    public async Task Three_choices_are_on_the_first_page_in_their_own_row()
    {
        var (rig, page) = await OpenAsync(new { prompts = new[] { Question(options: new[] { "kawa", "herbata", "woda" }.Select(label => new { label, description = $"Wybieram {label}." })) } });
        using var _ = rig;
        Assert.Equal(["back", "chat", "text", "empty", "empty", "choice", "choice", "choice"], page.Keys().Select(key => key.Split('|')[0]));
    }

    [Fact]
    public async Task Five_choices_with_a_short_question_need_one_page()
    {
        var (rig, page) = await OpenAsync(new { prompts = new[] { Question(options: Enumerable.Range(1, 5).Select(i => new { label = $"{i}", description = "" })) } });
        using var _ = rig;
        Assert.Equal(["back", "chat", "text", "choice", "choice", "choice", "choice", "choice"], page.Keys().Select(key => key.Split('|')[0]));
    }

    [Fact]
    public async Task Many_choices_go_to_the_next_page()
    {
        var (rig, page) = await OpenAsync(new { prompts = new[] { Question(options: Enumerable.Range(1, 8).Select(i => new { label = $"Choice {i}", description = "" })) } });
        using var _ = rig;
        Assert.Equal(16, page.Keys().Count);
        Assert.Equal(["back|a", "back|a"], [page.Keys()[0], page.Keys()[8]]);
        Assert.Equal(8, page.Keys().Count(key => key.StartsWith("choice|", StringComparison.Ordinal)));
    }

    public static TheoryData<string, object> NoAnswerHere() => new()
    {
        { "a long command", new { approvals = new[] { Approval(command: string.Concat(Enumerable.Repeat("echo one two three; ", 40))) } } },
        { "a long folder", new { approvals = new[] { Approval(cwd: "/" + new string('x', 900)) } } },
        { "spaces that push words away", new { approvals = new[] { Approval(command: "ls" + new string(' ', 900) + "; rm -rf ~") } } },
        { "a hidden mark", new { approvals = new[] { Approval(command: "echo a\u202Eb") } } },
        { "a control character", new { approvals = new[] { Approval(command: "echo a\u001b[8m rm") } } },
        { "an emoji", new { approvals = new[] { Approval(command: "echo 🚀") } } },
        { "letters from right to left", new { approvals = new[] { Approval(command: "echo שלום") } } },
        { "nothing to name", new { approvals = new[] { Approval(command: null, reason: "Please") } } },
        { "a new field", new { approvals = new[] { new { requestId = "r", kind = "command", command = "ls", danger = "high" } } } },
        { "unknown permissions", new { approvals = new[] { Approval(permissions: new { camera = true }) } } },
        { "no id", new { approvals = new[] { new { kind = "command", command = "ls" } } } },
        { "an id that changes the path", new { approvals = new[] { Approval("..") } } },
        { "two questions", new { prompts = new[] { Question(questions: 2) } } },
        { "more than one choice", new { prompts = new[] { Question(multiSelect: true) } } },
        { "free text", new { prompts = new[] { new { requestId = "q", questions = new[] { new { id = "x", question = "Name?", options = (object?)null } } } } } },
        { "two choices that look the same", new { prompts = new[] { Question(options: new[] { new { label = "Yes 🟢", description = "" }, new { label = "Yes 🔴", description = "" } }) } } },
        { "a choice of only emoji", new { prompts = new[] { Question(options: new[] { new { label = "👍", description = "" } }) } } },
        { "a long choice", new { prompts = new[] { Question(options: new[] { new { label = new string('w', 90), description = "" } }) } } },
        { "a long description of a choice", new { prompts = new[] { Question(options: new[] { new { label = "Yes", description = string.Concat(Enumerable.Repeat("and it deletes more ", 40)) } }) } } },
        { "a description that needs its emoji", new { prompts = new[] { Question(options: new[] { new { label = "Plan", description = "Backup: ✅, public: ❌" } }) } } },
        { "a question that needs its emoji", new { prompts = new[] { new { requestId = "q", questions = new[] { new { id = "x", question = "Backup ❌, go on?", options = new[] { new { label = "Yes" } } } } } } } },
        { "a label that needs its emoji", new { prompts = new[] { Question(options: new[] { new { label = "Backup ✅, public ❌", description = "" } }) } } },
        { "a header that needs its emoji", new { prompts = new[] { new { requestId = "q", questions = new[] { new { id = "x", header = "Backup ❌", question = "Go on?", options = new[] { new { label = "Yes" } } } } } } } },
        { "two labels that differ only in their emoji", new { prompts = new[] { Question(options: new[] { new { label = "✅ Backup", description = "One" }, new { label = "❌ Backup", description = "Two" } }) } } },
        { "two choices with one label", new { prompts = new[] { Question(options: new[] { new { label = "Plan", description = "With a backup" }, new { label = "Plan", description = "Without a backup" } }) } } },
        { "a description of only symbols", new { prompts = new[] { Question(options: new[] { new { label = "Yes", description = "⚠️ ✓" } }) } } },
        { "a long header", new { prompts = new[] { new { requestId = "q", questions = new[] { new { id = "x", header = new string('h', 400), question = "Go on?", options = new[] { new { label = "Yes" } } } } } } } },
        { "a question of only emoji", new { prompts = new[] { new { requestId = "q", questions = new[] { new { id = "x", question = "❓", options = new[] { new { label = "Yes" } } } } } } } },
        { "a new field of a question", new { prompts = new[] { new { requestId = "q", questions = new[] { new { id = "x", question = "Go on?", options = new[] { new { label = "Yes", danger = true } } } } } } } },
        { "a new field that is false", new { approvals = new[] { new { requestId = "r", kind = "command", command = "ls", sandbox = false } } } },
        { "a part is missing", new { approvals = new[] { new { requestId = "r", kind = "command", command = "ls", truncated = true } } } },
        { "an unknown kind", new { approvals = new[] { new { requestId = "r", kind = "payment", command = "ls" } } } },
        { "a secret", new { prompts = new[] { new { requestId = "q", requiresOpenBot = true, questions = Array.Empty<object>() } } } },
        { "the browser", new { browserTakeovers = new[] { new { requestId = "b", requiresOpenBot = true } } } },
    };

    [Theory]
    [MemberData(nameof(NoAnswerHere))]
    public async Task What_a_key_cannot_show_or_send_has_no_answer_key(string what, object pending)
    {
        var (rig, page) = await OpenAsync(pending);
        using var _ = rig;
        Assert.DoesNotContain(page.Keys(), key => key.StartsWith("yes|", StringComparison.Ordinal) || key.StartsWith("no|", StringComparison.Ordinal) || key.StartsWith("choice|", StringComparison.Ordinal) || key.StartsWith("pick|", StringComparison.Ordinal));
        Assert.True(Words(page, Texts.English).Replace('\n', ' ').Contains("Press Open chat") && Words(page, Texts.Polish).Replace('\n', ' ').Contains("Otwórz czat"), what);
        Assert.Equal(8, page.Keys().Count);
        foreach (var key in new[] { "yes|a|1", "yes|a|2", "no|a|2", "choice|a|2|0" })
        {
            await page.PressAsync(key);
        }

        Assert.Empty(await SentAsync(rig));
        await page.PressAsync(Find(page, "chat")!);
        Assert.Equal(["openbot://chat/local/a"], rig.System.Opened);
    }

    [Fact]
    public async Task Permissions_and_the_place_of_a_change_are_named()
    {
        var (rig, page) = await OpenAsync(new { approvals = new[] { Approval(command: null, cwd: null, reason: null, grantRoot: "/tmp/a", permissions: new { fileSystem = new { read = new[] { "/r1", "/r2" }, write = Array.Empty<string>() }, network = true }) } });
        using var _ = rig;
        Assert.Equal("Change in /tmp/a Wants to read /r1 /r2 Wants internet yes", Words(page, Texts.English).Replace('\n', ' '));
        Assert.NotNull(Find(page, "yes"));
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("gone")]
    [InlineData("error")]
    [InlineData("slow")]
    public async Task An_answer_that_does_not_arrive_is_not_sent_again(string problem)
    {
        var approval = problem == "owner" ? (object)new { requestId = "r1", kind = "command", command = "ls", truncated = false } : Approval();
        var (rig, page) = await OpenAsync(new { approvals = new[] { approval } });
        using var _ = rig;
        var yes = Find(page, "yes")!;
        switch (problem)
        {
            case "owner": await rig.Mock.PostAsync("/mock/pending", new { a = new { approvals = new[] { new { requestId = "r1", kind = "command", command = "ls", onlyOwner = true } } } }); break;
            case "gone": await rig.Mock.PostAsync("/mock/pending", new { }); break;
            case "error": await rig.Mock.PostAsync("/mock/fail", new { status = 500 }); break;
            case "slow": await rig.Mock.PostAsync("/mock/slow", new { ms = 3500 }); break;
        }

        await page.PressAsync(yes);
        rig.Now += TimeSpan.FromSeconds(5);
        await page.PressAsync(yes);
        Assert.Single(await SentAsync(rig));
        if (problem == "slow")
        {
            // OpenBot did take it, but the plugin did not hear that: it says so and does not claim that it was sent.
            Assert.DoesNotContain(page.Keys(), key => page.Tile(key, Texts.English)!.Lines?.Any(line => line.Text == "Sent") == true);
            Assert.Contains("Unclear", string.Join(' ', rig.Log));
        }
        else if (problem == "owner")
        {
            // The new field makes the request one for OpenBot only.
            Assert.Null(Find(page, "yes"));
            Assert.Contains("NotAllowed", string.Join(' ', rig.Log));
        }
        else
        {
            Assert.Null(Find(page, "yes"));
        }
    }

    [Fact]
    public async Task After_a_restart_of_OpenBot_the_answer_goes_with_the_new_token()
    {
        var (rig, page) = await OpenAsync(new { approvals = new[] { Approval() } });
        using var _ = rig;
        await rig.Mock.PostAsync("/mock/restart", new { });
        await page.PressAsync(Find(page, "yes")!);
        Assert.Single(await SentAsync(rig));
    }

    [Fact]
    public async Task Without_an_answer_from_OpenBot_an_old_request_cannot_be_approved()
    {
        var (rig, page) = await OpenAsync(new { approvals = new[] { Approval() } });
        using var _ = rig;
        var yes = Find(page, "yes")!;
        await rig.Mock.PostAsync("/mock/fail", new { status = 500 });
        await page.RefreshAsync();
        await page.PressAsync(yes);
        Assert.Empty(await SentAsync(rig));
        Assert.Equal("No answer", page.Tile(Find(page, "note")!, Texts.English)!.Lines![0].Text);
        await rig.Mock.PostAsync("/mock/fail", new { status = 0 });
        await page.RefreshAsync();
        Assert.NotNull(Find(page, "yes"));
    }

    [Fact]
    public async Task Page_of_a_working_agent_and_the_way_back()
    {
        using var rig = new Rig();
        await rig.Mock.PostAsync("/mock/agents", new[] { new { id = "a", name = "Ada", status = "working", turnStartedAt = "2030-01-01T11:46:00.000Z", queuedMessages = 2, routines = new object[] { new { }, new { }, new { } } } });
        await rig.CheckAsync(0);
        var page = new AgentPage(rig.Engine, () => rig.Now);
        var changes = 0;
        page.Changed += () => changes++;
        Assert.Equal(["agent|a"], page.Keys());
        await page.PressAsync("agent|a");
        Assert.True(changes > 0);
        Assert.Equal(["14m", "2", "3"], new[] { "time|a", "queue|a", "routines|a" }.Select(key => page.Tile(key, Texts.English)!.Lines![0].Text));
        Assert.All(page.Keys(), key => Assert.NotNull(page.Tile(key, Texts.Polish)));
        await page.PressAsync("back|a");
        Assert.Equal(["agent|a"], page.Keys());
        await rig.Mock.SetAgentsAsync();
        await rig.CheckAsync();
        Assert.Empty(await SentAsync(rig));
    }

    [Fact]
    public void Wrap_keeps_every_letter_and_the_width()
    {
        foreach (var text in new[] { "npm install --save-dev typescript", new string('x', 100), "a  b   c", "Zażółć gęślą jaźń, a potem /Users/ada/very-long-folder-name/x", "数据分析助手 数据分析助手 数据", "\tone\n\ntwo" })
        {
            foreach (var size in TextSize.All)
            {
            var lines = KeyText.Wrap(text, size.LineWidth);
            Assert.All(lines, line => Assert.True(KeyText.Width(line) <= size.LineWidth + 0.001, line));
            Assert.Equal(string.Concat(text.Where(letter => !char.IsWhiteSpace(letter))), string.Concat(lines.SelectMany(line => line).Where(letter => !char.IsWhiteSpace(letter))));
            }
        }
    }

    [Fact]
    public async Task Key_of_one_agent_opens_its_page_and_keeps_its_place()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("a", "Ada"), ("b", "Bo"));
        await rig.CheckAsync(0);
        Assert.Equal(["a", "b", null], new[] { 0, 1, 2 }.Select(rig.Engine.AgentInSlot));

        // Another order, a new agent and a restart of the plugin change nothing.
        await rig.Mock.SetAgentsAsync(("c", "Cy"), ("b", "Bo"));
        await rig.CheckAsync(31);
        using var again = rig.NewEngine();
        Assert.Equal(["a", "b", "c"], new[] { 0, 1, 2 }.Select(again.AgentInSlot));

        await rig.Mock.PostAsync("/mock/pending", new { b = new { approvals = new[] { Approval() } }, c = new { approvals = new[] { Approval("r9", "other") } } });
        var slot = 1;
        var page = new AgentPage(rig.Engine, () => rig.Now, () => rig.Engine.AgentInSlot(slot));
        await page.RefreshAsync();
        Assert.Equal(["state", "chat", "text", "text", "text", "yes", "no", "empty"], page.Keys().Select(key => key.Split('|')[0]));
        Assert.Equal(["b"], page.AgentsOnKeys());

        // If the place ever goes to another agent, the request of the old one is not shown under the new name.
        rig.Now += TimeSpan.FromSeconds(2);
        var yes = Find(page, "yes")!;
        slot = 2;
        Assert.Null(Find(page, "yes"));
        await page.PressAsync(yes);
        await page.PressAsync(yes.Replace("|b|", "|c|"));
        Assert.Empty(await SentAsync(rig));
        slot = 1;
        await page.PressAsync(yes);
        Assert.Equal(["/v1/agents/b/approvals/r1/respond {\"decision\":\"accept\"}"], await SentAsync(rig));
        slot = 9;
        Assert.Equal(["none"], page.Keys());
    }

    [Fact]
    public async Task Only_16_agents_get_a_place()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(Enumerable.Range(0, 20).Select(i => ($"a{i}", $"A{i}")).ToArray());
        await rig.CheckAsync(0);
        Assert.Equal(Enumerable.Range(0, KeypadEngine.Slots).Select(i => $"a{i}"), Enumerable.Range(0, KeypadEngine.Slots).Select(rig.Engine.AgentInSlot));
    }
}
