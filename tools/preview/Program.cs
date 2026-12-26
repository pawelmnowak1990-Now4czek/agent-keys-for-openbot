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

BitmapImage Agent(Int32 size, Object texts, String id, String name, String status, String age = null, Double phase = 0.08) =>
    (BitmapImage)Call(null, Plug("KeyImages"), "Agent", (PluginImageSize)size, texts, Activator.CreateInstance(Core("AgentView"), id, name, Status(status), age), phase);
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
        Call(null, Plug("PluginRuntime"), "Shutdown");
    }

    var requests = await http.GetFromJsonAsync<System.Text.Json.JsonElement[]>(url + "/mock/requests");
    Check(requests.All(request => request.GetProperty("method").GetString() == "GET"), $"{requests.Length} requests, all GET");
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
BitmapImage[] Keypad(Int32 size, Object texts) => team.Select((agent, i) => Agent(size, texts, $"agent-{i * 7}", agent.Name, agent.Status, agent.Age)).ToArray();
String[] states = ["Queued", "Offline", "NoAnswer", "NoAccess", "OldOpenBot", "UnsupportedProcessor"];
String[] problems = ["None", "Offline", "NoAgents", "NoAnswer", "OldOpenBot", "UnsupportedProcessor"];
BitmapImage[] States(Int32 size) => new[] { english, polish }.SelectMany(texts =>
    states.Select(state => Agent(size, texts, "agent-7", "Research", state)).Concat(problems.Select(problem => Show(size, texts, problem)))).ToArray();

Sheet("keypad-116.png", 3, 1, Keypad(116, english));
Sheet("keypad-116-x3.png", 3, 3, Keypad(116, english));
Sheet("keypad-80.png", 3, 1, Keypad(80, polish));
Sheet("states-116-x2.png", 6, 2, States(116));
Sheet("team-30.png", 10, 1, Enumerable.Range(0, 30).Select(i => Agent(116, polish, $"agent-{i:0000}", i < odd.Length ? odd[i] : $"Agent {i + 1}", i % 5 == 0 ? "Working" : i % 7 == 0 ? "NeedsPerson" : "Ready", i % 5 != 0 && i % 7 != 0 && i % 3 == 0 ? "5m" : null)).ToArray());
Sheet("dots-116.png", 8, 1, Enumerable.Range(0, 8).Select(i => Agent(116, english, "agent-0", "Ada", "Working", null, i / 8.0)).ToArray());
Console.WriteLine($"Group ids for the localization files: {String.Join(", ", new[] { "Playback", "OpenBot", "Agents" }.Select(name => $"{name} = {name.GetKnuthHash():X16}{name.Length:X4}"))}");
Console.WriteLine(failures == 0 ? "PREVIEW OK" : $"PREVIEW FAILED: {failures}");
return failures;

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
        using var tile = SkiaSharp.SKBitmap.Decode(tiles[i].ToArray());
        surface.Canvas.DrawBitmap(tile, SkiaSharp.SKRect.Create(Gap + (i % columns * (cell + Gap)), Gap + (i / columns * (cell + Gap)), cell, cell), new SkiaSharp.SKPaint { FilterQuality = SkiaSharp.SKFilterQuality.None });
    }

    using var image = surface.Snapshot();
    File.WriteAllBytes(Path.Combine(output, file), image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray());
}
