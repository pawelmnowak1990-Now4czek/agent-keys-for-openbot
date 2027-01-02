// Loads the built plugin outside the Logi Plugin Service, checks its actions against the mock for teams of 0, 1 and 30
// agents, and draws preview sheets with the same code that draws the keys. Does not connect to OpenBot.
// Usage: dotnet run --project tools/preview -- <AgentKeysPlugin.dll> <repository> <folder for the PNG files>
using System.Diagnostics;
using System.Net.Http.Json;
using System.Reflection;
using Loupedeck;

const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
var assembly = Assembly.LoadFrom(Path.GetFullPath(args[0]));
var repo = Path.GetFullPath(args[1]);
var output = Directory.CreateDirectory(args[2]).FullName;
var failures = 0;
void Check(Boolean ok, String what)
{
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
    failures += ok ? 0 : 1;
}

Type Core(String name) => assembly.GetType("AgentKeys.Core." + name, true);
Type Plug(String name) => assembly.GetType("Loupedeck.AgentKeysPlugin." + name, true);
Object Call(Object target, Type type, String name, params Object[] arguments) => type.GetMethod(name, Any).Invoke(target, arguments);
Object Status(String name) => Enum.Parse(Core("AgentStatus"), name);
Object Problem(String name) => Enum.Parse(Core("Problem"), name);
var english = Core("Texts").GetField("English", Any).GetValue(null);
var polish = Core("Texts").GetField("Polish", Any).GetValue(null);

Object Kind(String name) => name == null ? null : Enum.Parse(Core("RequestKind"), name);
Object NewView(String id, String name, Object status, String age, Object character, Object portrait, String asks = null, String works = null, Int32 queued = 0) =>
    Activator.CreateInstance(Core("AgentView"), id, name, status, age, character, portrait, Kind(asks), works, queued);
BitmapImage Agent(Int32 size, Object texts, String id, String name, String status, String age = null, Double phase = 0.08) =>
    (BitmapImage)Call(null, Plug("KeyImages"), "Agent", (PluginImageSize)size, texts, NewView(id, name, Status(status), age, null, null), phase, false, false, null);
IReadOnlyList<Object> queue = [.. (System.Collections.IEnumerable)Core("Character").GetField("Queue", Any).GetValue(null)];
BitmapImage Bot(Int32 size, Object texts, Int32 place, String name, String status, String age = null, Double phase = 0.08) =>
    (BitmapImage)Call(null, Plug("KeyImages"), "Agent", (PluginImageSize)size, texts, NewView("agent-" + place, name, Status(status), age, queue[place], null), phase, false, false, null);
BitmapImage Show(Int32 size, Object texts, String problem) => (BitmapImage)Call(null, Plug("KeyImages"), "ShowOpenBot", (PluginImageSize)size, texts, Problem(problem));

// 1. The real actions, connected to the mock.
String[] odd = ["Ada", "Customer Support", "The agent that answers every customer question at night", "🦊 Fox", "🚀", "Zażółć gęślą jaźń", "ŻÓŁTA ŁÓDŹ", "WWWWWWWWWWWWWWWW", "数据分析助手", "Ana-Lucía (beta) 2", "👩‍💻 Dev", "x"];
var temp = Directory.CreateTempSubdirectory("agent-keys-preview-").FullName;
Environment.SetEnvironmentVariable("OPENBOT_AUTOMATION_DIR", Path.Combine(temp, "automation"));
var node = File.Exists("/opt/homebrew/bin/node") ? "/opt/homebrew/bin/node" : "node";
using (var mock = Process.Start(new ProcessStartInfo(node, [Path.Combine(repo, "tools", "mock-openbot.mjs"), Path.Combine(temp, "automation")]) { RedirectStandardInput = true, RedirectStandardOutput = true }))
using (var http = new HttpClient())
{
    var url = mock.StandardOutput.ReadLine();
    foreach (var count in new[] { 0, 1, 30 })
    {
        var names = Enumerable.Range(0, count).Select(i => i < odd.Length ? odd[i] : $"Agent {i + 1}").ToArray();
        await http.PostAsJsonAsync(url + "/mock/agents", names.Select((name, i) => new { id = $"agent-{i:0000}", name }));
        Environment.SetEnvironmentVariable("AGENT_KEYS_DATA", Path.Combine(temp, "data" + count));
        using var plugin = (Plugin)Activator.CreateInstance(Plug("AgentKeysPlugin"));
        var engine = Plug("PluginRuntime").GetProperty("Engine", Any).GetValue(null);
        await (Task)Call(engine, Core("KeypadEngine"), "CheckAsync", CancellationToken.None);
        var command = (PluginDynamicCommand)Activator.CreateInstance(Plug("AgentCommand"));
        var parameters = (PluginActionParameter[])Call(command, typeof(PluginDynamicAction), "GetParameters");
        Check(parameters.Length == Math.Max(count, 1), $"{count} agents: {parameters.Length} actions, problem: {Core("KeypadEngine").GetProperty("Problem").GetValue(engine)}");
        Check(count == 0 || parameters.Select(parameter => parameter.DisplayName).SequenceEqual(names), "  names in the action list are complete");
        var drawn = parameters.Count(parameter => Call(command, Plug("AgentCommand"), "GetCommandImage", parameter.Name, PluginImageSize.Width116) is BitmapImage);
        Check(drawn == parameters.Length, $"  {drawn} keys drawn");
        if (count == 1)
        {
            var (used, free) = ((PluginDynamicFolder)Activator.CreateInstance(Plug("AgentSlot01")), (PluginDynamicFolder)Activator.CreateInstance(Plug("AgentSlot02")));
            Check(used.DisplayName == names[0] && free.DisplayName != names[0] && free.GroupName != used.GroupName, $"  key \"{used.DisplayName}\" is in \"{used.GroupName}\", \"{free.DisplayName}\" is in \"{free.GroupName}\"");
        }

        if (count == 30)
        {
            // The pages of the "Avatars" folder, step by step, as on the keypad: 9 keys on a page.
            var folder = (PluginDynamicFolder)Activator.CreateInstance(Plug("AvatarsFolder"));
            folder.Load();
            try
            {
                folder.Activate();
            }
            catch (NullReferenceException e) when (OnlyInService(e))
            {
            }

            typeof(PluginDynamicFolder).GetProperty("Plugin", Any).SetValue(folder, plugin);
            var picker = Plug("AvatarsFolder").GetField("_picker", Any).GetValue(folder);
            Check(folder.GetButtonImage(PluginImageSize.Width116) != null, $"folder \"{folder.GetButtonDisplayName(PluginImageSize.Width116)}\"");
            void Press(String key) => Call(picker, Core("AvatarPicker"), "Press", key);
            void Pages(String file, Object texts)
            {
                var keys = (IReadOnlyList<String>)Call(picker, Core("AvatarPicker"), "Keys");
                var tiles = WithSystemKeys(keys.Select(key => Tile(key, texts)));
                Check(tiles.All(tile => tile != null), $"  {file}: {keys.Count} keys, {tiles.Count / 9} pages");

                PageSheet(file, 2, tiles);
            }

            BitmapImage Tile(String key, Object texts) => folder.GetCommandImage(key, PluginImageSize.Width116) == null ? null
                : (BitmapImage)Call(null, Plug("KeyImages"), "Picker", PluginImageSize.Width116, Call(picker, Core("AvatarPicker"), "Tile", key, texts));
            Pages("folder-1-agents.png", english);
            foreach (var (texts, language) in new[] { (english, "en"), (polish, "pl") })
            {
                Press("agent|agent-0001");
                Pages($"folder-2-shapes-{language}.png", texts);
                Press("shape|agent-0001|cloud|green");
                Pages($"folder-3-colours-{language}.png", texts);
                Press("back|agent-0001|cloud");
                Press("back|agent-0001");
            }

            // The same through the methods that the Logi service calls: open, choose, and see the new picture.
            var before = folder.GetCommandImage("agent|agent-0001", PluginImageSize.Width116).ToArray();
            foreach (var key in new[] { "agent|agent-0001", "shape|agent-0001|cloud|green", "colour|agent-0001|cloud|pink" })
            {
                var actions = folder.GetButtonPressActionNames(DeviceType.Loupedeck70).ToArray();
                Check(actions.Any(name => ActionString.FromString(name).ActionParameter == key), $"  key {key} is on the page");
                try
                {
                    folder.RunCommand(key);
                }
                catch (NullReferenceException e) when (OnlyInService(e))
                {
                    // The choice is made. Only the call that tells the service about the new picture needs the service.
                }
            }

            Check(ActionString.FromString(folder.GetButtonPressActionNames(DeviceType.Loupedeck70).First()).ActionParameter == "agent|agent-0000", "  after the choice: the agents again");
            Check(!before.SequenceEqual(folder.GetCommandImage("agent|agent-0001", PluginImageSize.Width116).ToArray()), "  the agent has a new picture");
            Press("agent|agent-0001");
            Pages("folder-4-after-choice-pl.png", polish);

            // The "Agents" folder: the list, and the page of one agent with an approval, a question, a long request and work.
            folder.Deactivate();
            var agents = (PluginDynamicFolder)Activator.CreateInstance(Plug("AgentsFolder"));
            agents.Load();
            typeof(PluginDynamicFolder).GetProperty("Plugin", Any).SetValue(agents, plugin);
            var page = Plug("AgentPageFolder").GetField("_page", Any).GetValue(agents);
            Check(agents.GetButtonImage(PluginImageSize.Width116) != null, $"folder \"{agents.GetButtonDisplayName(PluginImageSize.Width116)}\"");
            async Task ShowPage(String file, Object texts, Object status, Object pending)
            {
                await http.PostAsJsonAsync(url + "/mock/agents", new[] { status });
                await http.PostAsJsonAsync(url + "/mock/pending", new Dictionary<String, Object> { ["agent-0001"] = pending });
                await (Task)Call(engine, Core("KeypadEngine"), "CheckAsync", CancellationToken.None);
                await (Task)Call(page, Core("AgentPage"), "PressAsync", "agent|agent-0001");
                Call(null, Plug("PluginRuntime"), "SetTexts", texts);
                var keys = (IReadOnlyList<String>)Call(page, Core("AgentPage"), "Keys");
                Check(agents.GetButtonPressActionNames(DeviceType.Loupedeck70).Count() == keys.Count, $"  {file}: {keys.Count} keys");
                PageSheet(file, 3, WithSystemKeys(keys.Select(key => agents.GetCommandImage(key, PluginImageSize.Width116))));
            }

            Object Ada(String status) => new { id = "agent-0001", name = "Research", status, turnStartedAt = DateTime.UtcNow.AddMinutes(-14).ToString("o"), queuedMessages = 2, routines = new Object[] { new { }, new { }, new { } } };
            var approval = new { requestId = "r1", kind = "command", command = "npm install @remotion/cli", cwd = "/Users/ada/projects/site-video", reason = "I need the video library to make the clip" };
            foreach (var (texts, language) in new[] { (english, "en"), (polish, "pl") })
            {
                await ShowPage($"page-1-approval-{language}.png", texts, Ada("needs-person"), new { approvals = new[] { approval } });
                await ShowPage($"page-2-question-{language}.png", texts, Ada("needs-person"), new { prompts = new[] { new { requestId = "q1", questions = new[] { new { id = "build", question = "Which build should I send to the testers?", options = new[] { new { label = "Debug", description = "Has the log" }, new { label = "Release", description = "Faster" }, new { label = "Both", description = "" } } } } } } });
                await ShowPage($"page-3-long-{language}.png", texts, Ada("needs-person"), new { approvals = new[] { new { requestId = "r2", kind = "command", command = "find . -name '*.png' -size +2M -exec sips -Z 1600 {} \\; && git add -A && git commit -m 'Smaller pictures' && git push origin main --force-with-lease && npm run build && npm run deploy -- --prod --verbose --no-cache --region eu-central-1 --confirm && rm -rf node_modules .cache dist/tmp", cwd = "/Users/ada/projects/site-video", reason = "Publish" } } });
                await ShowPage($"page-4-works-{language}.png", texts, Ada("working"), new { });
            }

            agents.Unload();

            // The key "Who waits", through the methods that the Logi service calls: nobody, one and two agents that wait.
            var who = (PluginDynamicFolder)Activator.CreateInstance(Plug("WaitingFolder"));
            who.Load();
            typeof(PluginDynamicFolder).GetProperty("Plugin", Any).SetValue(who, plugin);
            var whoPage = Plug("AgentPageFolder").GetField("_page", Any).GetValue(who);
            var question = new { prompts = new[] { new { requestId = "q1", questions = new[] { new { id = "b", header = "", question = "Którą wersję strony wysłać do testów?", options = new[] { new { label = "Nową", description = "" }, new { label = "Obecną", description = "" } } } } } } };
            Call(null, Plug("PluginRuntime"), "SetTexts", polish);
            await http.PostAsJsonAsync(url + "/mock/pending", new Dictionary<String, Object> { ["agent-0001"] = question, ["agent-0002"] = new { approvals = new[] { approval } } });
            // A question with long descriptions, as agents really ask, and the page of its first choice.
            await http.PostAsJsonAsync(url + "/mock/agents", new[] { new { id = "agent-0001", name = "Research", status = "needs-person" } });
            await http.PostAsJsonAsync(url + "/mock/pending", new Dictionary<String, Object> { ["agent-0001"] = new { prompts = new[] { new { requestId = "q9", questions = new[] { new { id = "b", header = "Wybór", question = "Co wolicie na wakacje 2027?", options = new[] { new { label = "Jezioro i góry", description = "Spokojniej, chłodniej i bliżej natury. Dwa noclegi nad Balatonem, potem tydzień w okolicy Bledu, krótsze przejazdy i mniej plażowania z dziećmi." }, new { label = "Morze w Chorwacji", description = "Siedem nocy blisko plaży, cieplej i więcej kąpieli, ale dłuższa droga autem." } } } } } } } });
            await (Task)Call(engine, Core("KeypadEngine"), "CheckAsync", CancellationToken.None);
            Call(whoPage, Core("AgentPage"), "Reset");
            await (Task)Call(whoPage, Core("AgentPage"), "RefreshAsync");
            foreach (var step in new[] { 1, 2 })
            {
                var keys = (IReadOnlyList<String>)Call(whoPage, Core("AgentPage"), "Keys");
                Check(keys.Any(key => key.StartsWith(step == 1 ? "pick|" : "send|", StringComparison.Ordinal)), $"long choices, step {step}: {String.Join(" ", keys.Select(key => key.Split('|')[0]))}");
                PageSheet($"long-choice-{step}-pl.png", 2, WithSystemKeys(keys.Select(key => who.GetCommandImage(key, PluginImageSize.Width116))));
                if (step == 2)
                {
                    Check(((ICollection<String>)Core("AgentPage").GetField("_unseen", Any).GetValue(whoPage)).Count == 0, "  after the pictures, \"Send\" is free");
                }

                if (step == 1)
                {
                    await Task.Delay(1100); // a new question takes no press in its first second
                    await (Task)Call(whoPage, Core("AgentPage"), "PressAsync", keys.First(key => key.StartsWith("pick|", StringComparison.Ordinal)));
                }
            }

            await http.PostAsJsonAsync(url + "/mock/pending", new Dictionary<String, Object> { ["agent-0001"] = question, ["agent-0002"] = new { approvals = new[] { approval } } });
            foreach (var count2 in new[] { 0, 1, 2 })
            {
                await http.PostAsJsonAsync(url + "/mock/agents", new[] { ("agent-0001", "Research"), ("agent-0002", "Ada"), ("agent-0003", "Writer") }.Select((one, i) => new { id = one.Item1, name = one.Item2, status = i < count2 ? "needs-person" : "ready" }));
                _ = who.GetButtonImage(PluginImageSize.Width116);
                await (Task)Call(engine, Core("KeypadEngine"), "CheckAsync", CancellationToken.None);
                Call(whoPage, Core("AgentPage"), "Reset");
                await (Task)Call(whoPage, Core("AgentPage"), "RefreshAsync");
                var keys = (IReadOnlyList<String>)Call(whoPage, Core("AgentPage"), "Keys");
                Check(who.GetButtonImage(PluginImageSize.Width116) != null && keys.Count > 1, $"who waits, {count2}: {String.Join(" ", keys.Select(key => key.Split('|')[0]))}");
                PageSheet($"who-page-{count2}-pl.png", 2, WithSystemKeys(keys.Take(8).Select(key => who.GetCommandImage(key, PluginImageSize.Width116))));
            }

            who.Unload();

            // The keys of single agents: one class for each place, a live picture, and the message that makes the service draw it.
            var slots = assembly.GetTypes().Where(type => !type.IsAbstract && Plug("AgentSlotFolder").IsAssignableFrom(type)).OrderBy(type => type.Name).ToArray();
            Check(slots.Length == (Int32)Core("KeypadEngine").GetField("Slots", Any).GetRawConstantValue(), $"{slots.Length} keys for single agents");
            var changed = new List<String>();
            plugin.ActionImageChanged += (_, e) => changed.Add($"{e.ActionName}___{e.ActionParameter}");
            var slot = (PluginDynamicFolder)Activator.CreateInstance(slots[0]);
            typeof(PluginDynamicFolder).GetProperty("Plugin", Any).SetValue(slot, plugin);
            slot.Load();
            var pictures = new List<BitmapImage>();
            foreach (var status in new[] { "ready", "working", "needs-person" })
            {
                await http.PostAsJsonAsync(url + "/mock/agents", new[] { new { id = "agent-0000", name = "Ada", status, turnStartedAt = status == "ready" ? null : DateTime.UtcNow.ToString("o") } });
                pictures.Add(slot.GetButtonImage(PluginImageSize.Width116));
                changed.Clear();
                await (Task)Call(engine, Core("KeypadEngine"), "CheckAsync", CancellationToken.None);
                pictures.Add(WithFolderMark(slot.GetButtonImage(PluginImageSize.Width116)));
                Console.WriteLine($"     {status}: {String.Join(", ", changed.Distinct())}");
            }

            Check(slot.DisplayName == "Ada" && changed.Contains($"#DynamicFolder___DynamicFolder#{slots[0].FullName}"), $"key \"{slot.DisplayName}\" ({slot.GroupName}) tells the service about a new picture");
            Check(File.Exists(Path.Combine(repo, "src", "Plugin", "package", "actionsymbols", $"#DynamicFolder___DynamicFolder#{slots[^1].FullName}.svg")), "  and has a symbol");
            var talk = new[] { ("Mów", false), ("Słucham", true), ("Czekaj", false) }.Select(state =>
                (BitmapImage)Call(null, Plug("KeyImages"), "Page", PluginImageSize.Width116, Activator.CreateInstance(Core("PageTile"), Enum.Parse(Core("PageTileKind"), "Talk"), "a", state.Item1, null, state.Item2, null))).ToArray();
            Sheet("talk-key.png", 3, 3, talk);

            // The page after the key is up: what the plugin heard, and how long until it goes.
            BitmapImage PageKey(String kind, String label, String[] lines)
            {
                var items = Array.CreateInstance(Core("TextLine"), lines.Length);
                for (var i = 0; i < lines.Length; i++)
                {
                    items.SetValue(Activator.CreateInstance(Core("TextLine"), lines[i], false), i);
                }

                return (BitmapImage)Call(null, Plug("KeyImages"), "Page", PluginImageSize.Width116, Activator.CreateInstance(Core("PageTile"), Enum.Parse(Core("PageTileKind"), kind), "a", label, items, kind is not ("Talk" or "SendNow"), Core("TextSize").GetField("Large", Any).GetValue(null)));
            }

            var heard = ((IReadOnlyList<String>)Call(null, Core("KeyText"), "Wrap", "Sprawdź proszę, czy na stronie działa formularz, i daj mi znać, co trzeba poprawić", 6.2)).Chunk(5).ToArray();
            PageSheet("voice-page-pl.png", 3, [System(), Bot(116, polish, 1, "Research", "Ready", "12m"), PageKey("OpenChat", "Otwórz czat", []), .. Enumerable.Range(0, 3).Select(i => PageKey("Text", "", i < heard.Length ? heard[i] : [])), PageKey("Decline", "Skasuj", []), PageKey("Value", "Wyślę za", ["3 s"]), PageKey("Talk", "Mów", [])]);
            PageSheet("send-now-pl.png", 3, [System(), Bot(116, polish, 1, "Research", "Ready", "12m"), PageKey("OpenChat", "Otwórz czat", []), .. Enumerable.Range(0, 3).Select(i => PageKey("Text", "", i < heard.Length ? heard[i] : [])), PageKey("Decline", "Skasuj", []), PageKey("Value", "Wyślę za", ["2 s"]), PageKey("SendNow", "Wyślij", [])]);
            BitmapImage Said(String state, String text = "", String problem = "", Int32 seconds = 0, Int32 percent = 0, Object texts = null) => (BitmapImage)Call(null, Plug("KeyImages"), "Spoken", PluginImageSize.Width116, texts ?? polish,
                NewView("agent-1", "Research", Status("Ready"), "12m", queue[1], null),
                Activator.CreateInstance(Core("VoiceView"), Enum.Parse(Core("VoiceState"), state), "agent-1", text, problem, TimeSpan.Zero, seconds, percent, false));
            Sheet("voice-agent-key-pl.png", 3, 3, [Bot(116, polish, 1, "Research", "Ready", "12m"), Said("Listening"), Said("Working"), Said("Text", "Zrób commit i push", seconds: 3), Said("Sent"), Said("Downloading", percent: 34)]);
            Sheet("voice-agent-key-en.png", 3, 3, [Said("Listening", texts: english), Said("Working", texts: english), Said("Text", "Make a commit and push", seconds: 3, texts: english), Said("Sent", texts: english), Said("Downloading", percent: 34, texts: english), Said("Problem", problem: "download", texts: english),
                Said("Problem", problem: "microphone", texts: english), Said("Problem", problem: "early", texts: english), Said("Problem", problem: "access", texts: english)]);
            Sheet("slot-key.png", 3, 3, [pictures[1], pictures[3], pictures[5]]);
            slot.Unload();
        }

        Call(null, Plug("PluginRuntime"), "Shutdown");
    }

    var requests = await http.GetFromJsonAsync<System.Text.Json.JsonElement[]>(url + "/mock/requests");
    Check(requests.All(request => request.GetProperty("method").GetString() == "GET"), $"{requests.Length} requests, all GET: without a press nothing is sent");
    mock.StandardInput.Close();
}

Directory.Delete(temp, true);

// 2. The width that the layout expects is not smaller than the drawn width.
foreach (var text in odd.Where(name => name != "🚀").Concat(["Illinois", "mmmmmm", "Your turn", "W kolejce", "Mac z Intelem", "0123456789"]))
{
    var clean = (String)Call(null, Core("KeyText"), "WithoutEmoji", text);
    var expected = (Double)Call(null, Core("KeyText"), "Width", clean) * 16;
    var real = Measure(clean, 16);
    Check(real > 0 && real <= expected, $"width \"{clean}\": drawn {real} px, expected {expected:F0} px");
}

// The band has its own bold font. Every text of the band, in both languages, must fit in the width that the layout expects.
foreach (var texts in new[] { english, polish })
{
    var onBand = Enum.GetNames(Core("AgentStatus")).Select(name => (String)texts.GetType().GetMethod("OnKey", [Core("AgentStatus")]).Invoke(texts, [Status(name)]))
        .Concat(Enum.GetNames(Core("Problem")).Select(name => (String)texts.GetType().GetMethod("OnKey", [Core("Problem")]).Invoke(texts, [Problem(name)])))
        .Concat(Enum.GetNames(Core("RequestKind")).Select(kind => (String)texts.GetType().GetMethod("OnKey", [Core("AgentView")]).Invoke(texts, [NewView("a", "A", Status("NeedsPerson"), null, null, null, kind)])))
        .Concat(new[] { 0, 1, 2 }.Select(count =>
        {
            var list = Array.CreateInstance(Core("AgentView"), count);
            for (var i = 0; i < count; i++)
            {
                list.SetValue(NewView("a", "A", Status("NeedsPerson"), null, null, null), i);
            }

            return (String)texts.GetType().GetMethod("OnKey", [Core("WaitingView")]).Invoke(texts, [Activator.CreateInstance(Core("WaitingView"), Problem("None"), list, 3, true)]);
        }))
        .Concat(["<1m", "47m", "23h", "364d"]).Where(text => text.Length > 0).Distinct();
    foreach (var text in onBand)
    {
        var (fitted, font) = ((String, Int32))Call(null, Core("KeyText"), "Fit", text, 110, 16, 12);
        var real = Measure(fitted, font, "BrownLogitechPan-Bold");
        Check(fitted == text && real > 0 && real <= 110, $"band \"{text}\": {font} px letters, drawn {real} of 110 px");
    }
}

// 3. Preview sheets.
(String Name, String Status, String Age)[] team =
[
    ("Ada", "Working", null), ("Research", "NeedsPerson", null), ("Inbox Helper", "Ready", "12m"),
    ("Writer", "Queued", null), ("Zażółć gęślą", "Ready", "3h"), ("🦊 Fox", "Working", null),
    ("Customer Support", "Ready", "<1m"), ("Night shift for all customer questions", "Ready", "2d"), ("ŻÓŁTA ŁÓDŹ", "NeedsPerson", null),
];
BitmapImage[] Keypad(Int32 size, Object texts) => team.Select((agent, i) => Bot(size, texts, i, agent.Name, agent.Status, agent.Age)).ToArray();
String[] states = ["Queued", "Offline", "NoAnswer", "NoAccess", "OldOpenBot", "UnsupportedProcessor"];
String[] problems = ["None", "Offline", "NoAgents", "NoAnswer", "OldOpenBot", "UnsupportedProcessor"];
BitmapImage[] States(Int32 size) => new[] { english, polish }.SelectMany(texts =>
    states.Select(state => Bot(size, texts, 1, "Research", state)).Concat(problems.Select(problem => Show(size, texts, problem)))).ToArray();

Sheet("keypad-116.png", 3, 1, Keypad(116, english));
Sheet("keypad-116-x3.png", 3, 3, Keypad(116, english));
Sheet("keypad-80.png", 3, 1, Keypad(80, polish));
Sheet("keypad-143.png", 3, 1, Keypad(143, polish));
Sheet("queue-80.png", 10, 1, Enumerable.Range(0, 80).Select(i => (BitmapImage)Call(null, Plug("KeyImages"), "OneCharacter", queue[i], 67)).ToArray());
Sheet("after-80.png", 3, 2, [Bot(116, english, 79, "Number 80", "Ready"), Agent(116, english, "agent-81", "Number 81", "Ready"), WithFolderMark((BitmapImage)Call(null, Plug("KeyImages"), "AvatarsFolder", PluginImageSize.Width116, polish))]);
Sheet("states-116-x2.png", 6, 2, States(116));
Sheet("team-30.png", 10, 1, Enumerable.Range(0, 30).Select(i => Bot(116, polish, i, i < odd.Length ? odd[i] : $"Agent {i + 1}", i % 5 == 0 ? "Working" : i % 7 == 0 ? "NeedsPerson" : "Ready", i % 5 != 0 && i % 7 != 0 && i % 3 == 0 ? "5m" : null)).ToArray());
Sheet("dots-116.png", 8, 1, Enumerable.Range(0, 8).Select(i => Bot(116, english, 0, "Ada", "Working", null, i / 8.0)).ToArray());

// The key "Who waits" in all its states, the words for what an agent waits for, and the time of the work.
foreach (var (texts, language) in new[] { (english, "en"), (polish, "pl") })
{
    Object One(Int32 place, String name, String status, String asks = null, String works = null, Int32 queued = 0) => NewView("agent-" + place, name, Status(status), null, queue[place], null, asks, works, queued);
    BitmapImage Key(Int32 size, Object view) => (BitmapImage)Call(null, Plug("KeyImages"), "Agent", (PluginImageSize)size, texts, view, 0.08, false, false, null);
    BitmapImage Who(Int32 size, String problem, Int32 seen, Boolean sure, params Object[] agents)
    {
        var list = Array.CreateInstance(Core("AgentView"), agents.Length);
        agents.CopyTo(list, 0);
        return (BitmapImage)Call(null, Plug("KeyImages"), "Waiting", (PluginImageSize)size, texts, Activator.CreateInstance(Core("WaitingView"), Problem(problem), list, seen, sure));
    }

    foreach (var size in new[] { 80, 116, 143 })
    {
        BitmapImage[] who =
        [
            Who(size, "None", 3, true), Who(size, "None", 1, true), Who(size, "None", 16, true, One(1, "Research", "NeedsPerson", "Approval")),
            Who(size, "None", 16, true, One(1, "Research", "NeedsPerson", "Approval"), One(2, "Ada", "NeedsPerson")),
            Who(size, "None", 16, true, [.. Enumerable.Range(1, 12).Select(i => One(i, "Ada", "NeedsPerson"))]), Who(size, "None", 3, false),
            Who(size, "Offline", 0, true), Who(size, "NoAnswer", 0, true), Who(size, "Checking", 0, true),
            Who(size, "NoAgents", 0, true), Who(size, "OldOpenBot", 0, true), Who(size, "UnsupportedProcessor", 0, true),
        ];
        BitmapImage[] agents =
        [
            Key(size, One(1, "Research", "NeedsPerson", "Approval")), Key(size, One(2, "Writer", "NeedsPerson", "Question", null, 1)), Key(size, One(3, "Inbox Helper", "NeedsPerson", "Browser")),
            Key(size, One(4, "View only", "NeedsPerson")), Key(size, One(5, "Ada", "Working")), Key(size, One(5, "Ada", "Working", null, "<1 min")),
            Key(size, One(6, "Fox", "Working", null, "47 min", 2)), Key(size, One(7, "Night", "Working", null, "23 h", 12)), Key(size, One(8, "Queue", "Queued", null, null, 3)),
        ];
        Sheet($"who-waits-{size}-{language}.png", 3, size == 116 ? 2 : 1, who);
        Sheet($"what-for-{size}-{language}.png", 3, size == 116 ? 2 : 1, agents);
    }
}

// With real avatars from OpenBot, when AVATARS is a folder with <name>-<46, 67, 83>.png. They belong to the user, so they are not in the repository.
if (Environment.GetEnvironmentVariable("AVATARS") is { Length: > 0 } avatars)
{
    var portraits = Directory.GetFiles(avatars, "*-67.png").Order().Select(file => Path.GetFileName(file)[..^7]).Select(name => (Name: name, Portrait: Activator.CreateInstance(Core("Portrait"), "v1", new[] { 46, 67, 83 }.ToDictionary(side => side, side => File.ReadAllBytes(Path.Combine(avatars, $"{name}-{side}.png")))))).ToArray();
    BitmapImage Real(Int32 size, Int32 i, String status, String age = null, Boolean back = false) => (BitmapImage)Call(null, Plug("KeyImages"), "Agent", (PluginImageSize)size, polish, NewView("agent-1", portraits[i % portraits.Length].Name, Status(status), age, queue[i], portraits[i % portraits.Length].Portrait), 0.08, back, back, null);
    foreach (var size in new[] { 80, 116, 143 })
    {
        Sheet($"real-{size}.png", 6, size == 116 ? 1 : 1, [Real(size, 0, "Working"), Real(size, 1, "NeedsPerson"), Real(size, 0, "Ready", "12m"), Real(size, 1, "Ready", "3h"), Real(size, 0, "Offline"), Real(size, 1, "Ready", null, true)]);
    }

    Sheet("real-116-x3.png", 3, 3, [Real(116, 0, "Working"), Real(116, 1, "NeedsPerson"), Real(116, 0, "Ready", "12m")]);
}

Console.WriteLine($"Group ids for the localization files: {String.Join(", ", new[] { "Playback", "OpenBot", "Agents" }.Select(name => $"{name} = {name.GetKnuthHash():X16}{name.Length:X4}"))}");
Console.WriteLine(failures == 0 ? "PREVIEW OK" : $"PREVIEW FAILED: {failures}");
return failures;

// CommandImageChanged goes through the plugin to the service, which is not here. Any other error is a real one.
Boolean OnlyInService(Exception e) => new StackTrace(e).GetFrame(0)?.GetMethod()?.Name == "CommandImageChanged";

// The service puts its own key first on each page of 9.
List<BitmapImage> WithSystemKeys(IEnumerable<BitmapImage> keys) =>
    keys.Chunk(8).SelectMany(page => page.Prepend(System()).Concat(Enumerable.Range(0, 8 - page.Length).Select(_ => Blank()))).ToList();

// The way out is drawn by the Logi service. The preview shows only its place.
BitmapImage System()
{
    using var builder = new BitmapBuilder(PluginImageSize.Width116);
    builder.Clear(new BitmapColor(60, 60, 60));
    builder.DrawText("Logi:\nback", BitmapColor.White, 20, 24);
    return builder.ToImage();
}

// The Logi service draws this mark on each key that opens a folder. The real one has round corners.
BitmapImage WithFolderMark(BitmapImage key)
{
    using var builder = new BitmapBuilder(PluginImageSize.Width116);
    builder.DrawImage(key, 0, 0);
    builder.FillRectangle(35, 0, 46, 12, BitmapColor.White);
    return builder.ToImage();
}

BitmapImage Blank()
{
    using var builder = new BitmapBuilder(PluginImageSize.Width116);
    builder.Clear(new BitmapColor(185, 185, 185));
    return builder.ToImage();
}

// Pages of 3 x 3 keys next to each other, with an empty column between them.
void PageSheet(String file, Int32 scale, List<BitmapImage> tiles)
{
    var pages = tiles.Chunk(9).ToArray();
    var ordered = new List<BitmapImage>();
    for (var row = 0; row < 3; row++)
    {
        for (var page = 0; page < pages.Length; page++)
        {
            ordered.AddRange(pages[page].Skip(row * 3).Take(3));
            if (page < pages.Length - 1)
            {
                ordered.Add(null);
            }
        }
    }

    Sheet(file, (pages.Length * 4) - 1, pages.Length > 2 ? 1 : scale, ordered.ToArray());
}

Int32 Measure(String text, Int32 font, String fontName = "Helvetica Neue")
{
    using var builder = new BitmapBuilder(font * 70, font * 2);
    builder.Clear(BitmapColor.Black);
    builder.DrawText(text, 0, 0, font * 70, font * 2, BitmapColor.White, font, font, fontName: fontName);
    using var bitmap = SkiaSharp.SKBitmap.Decode(builder.ToArray());
    var columns = Enumerable.Range(0, bitmap.Width).Where(x => Enumerable.Range(0, bitmap.Height).Any(y => bitmap.GetPixel(x, y).Red > 60)).ToArray();
    return columns.Length == 0 ? 0 : columns[^1] - columns[0] + 1;
}

// Larger tiles repeat each pixel, so the sheet shows the real sharpness.
void Sheet(String file, Int32 columns, Int32 scale, BitmapImage[] tiles)
{
    const Int32 Gap = 10;
    using var first = SkiaSharp.SKBitmap.Decode(tiles[0].ToArray());
    var cell = first.Width * scale;
    var rows = (tiles.Length + columns - 1) / columns;
    using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo((columns * (cell + Gap)) + Gap, (rows * (cell + Gap)) + Gap));
    surface.Canvas.Clear(new SkiaSharp.SKColor(205, 205, 205));
    for (var i = 0; i < tiles.Length; i++)
    {
        if (tiles[i] == null)
        {
            continue;
        }

        using var tile = SkiaSharp.SKBitmap.Decode(tiles[i].ToArray());
        surface.Canvas.DrawBitmap(tile, SkiaSharp.SKRect.Create(Gap + (i % columns * (cell + Gap)), Gap + (i / columns * (cell + Gap)), cell, cell), new SkiaSharp.SKPaint { FilterQuality = SkiaSharp.SKFilterQuality.None });
    }

    using var image = surface.Snapshot();
    File.WriteAllBytes(Path.Combine(output, file), image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray());
}
