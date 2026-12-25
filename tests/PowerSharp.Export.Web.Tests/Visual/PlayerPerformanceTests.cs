// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json.Nodes;
using PowerSharp.Animation;
using PowerSharp.Export.Web.Tests.Html5;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Visual;

/// <summary>
/// How fast the player answers a key and draws a slide with 20 animated layers (NFR-WEB-003), read from a trace of Chromium. What the page does is always checked: each key is a step, and
/// all layers move at the same time. The times are always measured and reported, and judged only when <c>POWERSHARP_PLAYER_PERFORMANCE</c> is <c>1</c>, because
/// other tests and other programs take the processor away; the nightly job that sets it runs nothing else.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Slow)]
[DoNotParallelize]
[Requirement("NFR-WEB-003")]
public sealed class PlayerPerformanceTests
{
    private const int Layers = 20;

    // One frame at 60 Hz, which is the 16 ms of the requirement.
    private const double StepLimit = 16;
    private const double FrameRate = 60;

    // The display of a browser without a window has 60 Hz. One frame more or less at the ends of the window is not a frame that is missing.
    private const double FrameRateTolerance = 0.5;

    // Something else on the computer can take one round. A player that is too slow is so in each of them.
    private const int Rounds = 3;

    private static readonly string[] s_categories = ["devtools.timeline", "disabled-by-default-devtools.timeline", "disabled-by-default-devtools.timeline.frame"];

    public required TestContext TestContext { get; set; }

    private CancellationToken Ct => TestContext.CancellationToken;

    private static bool IsJudged => Environment.GetEnvironmentVariable("POWERSHARP_PLAYER_PERFORMANCE") == "1";

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public async Task AKey_AdvancesAStepWithinOneFrame()
    {
        using Presentation deck = CreateDeck(EffectTrigger.OnClick, ms: 100);
        string markup = Html5Deck.Export(deck);
        var medians = new List<double>();
        for (int round = 0; round < Rounds; round++)
        {
            await using BrowserPage page = await BrowserPage.OpenAsync(markup, Ct, hasClock: false);
            await SettleAsync(page);
            List<JsonNode> trace = await page.TraceAsync(s_categories, async () =>
            {
                for (int i = 0; i < Layers; i++)
                {
                    await page.KeyAsync("ArrowRight", Ct);
                    await Task.Delay(150, Ct);
                }
            }, Ct);
            Assert.AreEqual(Layers.ToString(CultureInfo.InvariantCulture), await page.EvalAsync("new URLSearchParams(location.hash.slice(1)).get('step')", Ct), "Every key is a step.");
            double[] steps = [.. StepsOf(trace).Order()];
            Assert.HasCount(Layers, steps);
            medians.Add(steps[steps.Length / 2]);
            Report($"Step, round {round + 1}: median {steps[steps.Length / 2]:0.0} ms, longest {steps[^1]:0.0} ms of work from the key to the frame that shows it");
        }

        if (IsJudged)
        {
            Assert.IsLessThanOrEqualTo(StepLimit, medians.Min());
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public async Task TwentyLayers_MoveAt60FramesASecond()
    {
        using Presentation deck = CreateDeck(EffectTrigger.WithPrevious, ms: 3000);
        string markup = Html5Deck.Export(deck);
        var rates = new List<double>();
        for (int round = 0; round < Rounds; round++)
        {
            await using BrowserPage page = await BrowserPage.OpenAsync(markup, Ct, hasClock: false);
            await SettleAsync(page);
            string running = string.Empty;
            List<JsonNode> trace = await page.TraceAsync(s_categories, async () =>
            {
                await page.KeyAsync("ArrowRight", Ct);
                await Task.Delay(1500, Ct);
                running = await page.EvalAsync("new Set(document.querySelector('.ps-stage').getAnimations({subtree:true}).filter(a=>a.playState==='running').map(a=>a.effect.target)).size", Ct);
                await Task.Delay(1000, Ct);
            }, Ct);
            Assert.AreEqual(Layers.ToString(CultureInfo.InvariantCulture), running, "All layers move at the same time.");
            (double rate, double work) = FramesOf(trace);
            rates.Add(rate);
            Report($"Animation, round {round + 1}: {rate:0.0} frames a second with {Layers} layers, {work:0.0} ms of work of the main thread for each");
        }

        if (IsJudged)
        {
            Assert.IsGreaterThanOrEqualTo(FrameRate - FrameRateTolerance, rates.Max());
        }
    }

    // Twenty shapes in a grid that fly in and turn, by one click each or all together after the first.
    private static Presentation CreateDeck(EffectTrigger next, double ms)
    {
        Presentation deck = Html5Deck.Create(0);
        for (int i = 0; i < Layers; i++)
        {
            AutoShape shape = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.RoundRectangle, HtmlDeck.Box(60 + (170 * (i % 5)), 40 + (120 * (i / 5)), 140, 90));
            shape.Name = "Layer " + (i + 1).ToString(CultureInfo.InvariantCulture);
            _ = Html5Deck.Add(deck, 0, i, i % 2 == 0 ? Html5Deck.FlyIn : Html5Deck.Spin, i == 0 ? EffectTrigger.OnClick : next, ms);
        }

        return deck;
    }

    // The page is drawn and the script has been compiled before anything is measured.
    private async Task SettleAsync(BrowserPage page)
    {
        _ = await page.EvalAsync("new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>setTimeout(done,300))))", Ct);
    }

    // The time that the main thread works from a key to the frame that shows what it did. How long it waits in between for the display is up to that.
    private static IEnumerable<double> StepsOf(List<JsonNode> trace)
    {
        JsonNode[] keys = KeysOf(trace);
        JsonNode[] own = [.. trace.Where(item => IsOn(item, keys[0]) && item["ph"]!.GetValue<string>() == "X")];
        JsonNode[] tasks = [.. own.Where(static item => Name(item) == "RunTask")];
        double[] commits = [.. own.Where(static item => Name(item) == "Commit").Select(EndOf).Order()];
        foreach (JsonNode key in keys)
        {
            double begin = StartOf(key);
            double end = commits.First(time => time > EndOf(key));
            yield return tasks.Sum(task => Math.Max(0, Math.Min(end, EndOf(task)) - Math.Max(begin, StartOf(task)))) / 1000;
        }
    }

    // The frames of the two seconds that begin when the first ones have been drawn.
    private static (double Rate, double Work) FramesOf(List<JsonNode> trace)
    {
        JsonNode key = KeysOf(trace)[0];
        double begin = EndOf(key) + 250_000;
        double end = begin + 2_000_000;
        int pid = key["pid"]!.GetValue<int>();
        JsonNode[] own = [.. trace.Where(item => item["pid"]!.GetValue<int>() == pid && item["ts"] is not null && StartOf(item) >= begin && StartOf(item) <= end)];
        double[] frames = [.. own.Where(static item => Name(item) == "DrawFrame").Select(StartOf).Order()];
        Assert.IsGreaterThan(1, frames.Length, "The trace has no frames.");
        double work = own.Where(item => IsOn(item, key) && Name(item) == "RunTask").Sum(static item => EndOf(item) - StartOf(item));
        return ((frames.Length - 1) * 1_000_000 / (frames[^1] - frames[0]), work / frames.Length / 1000);
    }

    private static JsonNode[] KeysOf(List<JsonNode> trace)
    {
        JsonNode[] keys = [.. trace.Where(static item => Name(item) == "EventDispatch" && item["args"]!["data"]!["type"]!.GetValue<string>() == "keydown").OrderBy(StartOf)];
        Assert.IsNotEmpty(keys, "The trace has no key.");
        return keys;
    }

    private static bool IsOn(JsonNode item, JsonNode other)
    {
        return item["pid"]!.GetValue<int>() == other["pid"]!.GetValue<int>() && item["tid"]!.GetValue<int>() == other["tid"]!.GetValue<int>();
    }

    private static string? Name(JsonNode item)
    {
        return item["name"]?.GetValue<string>();
    }

    private static double StartOf(JsonNode item)
    {
        return item["ts"]!.GetValue<double>();
    }

    private static double EndOf(JsonNode item)
    {
        return StartOf(item) + (item["dur"]?.GetValue<double>() ?? 0);
    }

    private void Report(FormattableString line)
    {
        TestContext.WriteLine(line.ToString(CultureInfo.InvariantCulture));
        File.AppendAllText(Path.Combine(TestContext.TestRunResultsDirectory ?? Path.GetTempPath(), "player-performance.md"), "- " + line.ToString(CultureInfo.InvariantCulture) + "\n");
    }
}
