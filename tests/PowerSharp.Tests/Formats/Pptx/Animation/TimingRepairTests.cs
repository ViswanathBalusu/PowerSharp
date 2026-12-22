// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Animation.TimingFixtures;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>What the reader repairs, what it refuses, and its limits (T20.08.07).</summary>
[TestClass]
[Requirement("FR-ANI-800")]
[Requirement("FR-ANI-804")]
[Requirement("FR-ANI-805")]
[Requirement("FR-ANI-812")]
public sealed class TimingRepairTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void DuplicateIds_AreRenumbered_AndConditionsFollow()
    {
        string first = Par("id=\"5\" dur=\"1\"");
        string second = Par("id=\"5\" dur=\"2\"");
        string condition = Par("id=\"6\"", "<p:stCondLst><p:cond evt=\"begin\" delay=\"0\"><p:tn val=\"5\"/></p:cond></p:stCondLst>");
        (SlideTiming timing, string codes) = Read(first + second + condition);
        TimeNode[] nodes = [.. timing.Root.Timing.Children];

        Assert.AreEqual("PS2002", codes);
        Assert.AreEqual(5u, nodes[0].Timing.Id);
        Assert.AreNotEqual(5u, nodes[1].Timing.Id);
        ConditionResolution found = nodes[2].Timing.StartConditions[0].Resolve(timing);
        Assert.AreSame(nodes[1], found.Node);
    }

    [TestMethod]
    [DataRow("dur=\"4294967296\"")]
    [DataRow("dur=\"-1\"")]
    [DataRow("dur=\"soon\"")]
    [DataRow("repeatDur=\"99999999999999999999\"")]
    [DataRow("repeatCount=\"1000000001\"")]
    [DataRow("presetID=\"x\"")]
    [DataRow("autoRev=\"maybe\"")]
    [DataRow("grpId=\"-1\"")]
    [DataRow("nodeType=\"\"")]
    [DataRow("spd=\"fast\"")]
    [DataRow("spd=\"99999999999%\"")]
    public void AnInvalidValue_IsNullAndStaysInTheFile(string attribute)
    {
        string xml = Timing(Par("id=\"2\" " + attribute));
        var codes = new List<string>();
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(xml), codes);
        CommonTimeNode node = presentation.Slides[0].Timing!.FindNode(2)!.Timing;

        Assert.HasCount(1, codes.Where(static code => code == "PS2003"));
        Assert.IsNull((object?)node.Duration ?? (object?)node.RepeatDuration ?? (object?)node.RepeatCount ?? (object?)node.PresetId ?? (object?)node.AutoReverse ?? (object?)node.GroupId ?? (object?)node.NodeType ?? node.Speed);
        node.EventFilter = "a";
        string saved = AnimationDeck.Tail(AnimationDeck.Save(presentation), "/ppt/slides/slide1.xml");
        Assert.Contains(attribute, saved);
        Assert.Contains("evtFilter=\"a\"", saved);
    }

    [TestMethod]
    public void TheGreatestValues_AreValid()
    {
        (SlideTiming timing, string codes) = Read(Par("id=\"2\" dur=\"4294967295\" repeatCount=\"1000000000\""));
        CommonTimeNode node = timing.FindNode(2)!.Timing;

        Assert.AreEqual(string.Empty, codes);
        Assert.AreEqual(1_000_000.0, node.RepeatCount!.Value.Count);
        Assert.AreEqual(TimeValue.MaxMilliseconds, node.Duration!.Value.Multiply(node.RepeatCount.Value).Milliseconds);
    }

    [TestMethod]
    public void AccelerateAndDecelerate_Above100Percent_AreScaled()
    {
        (SlideTiming timing, string codes) = Read(Par("id=\"2\" accel=\"90000\" decel=\"60000\""));
        CommonTimeNode node = timing.FindNode(2)!.Timing;

        Assert.AreEqual("PS2017", codes);
        Assert.AreEqual((60_000, 40_000), (node.Accelerate!.Value.Units, node.Decelerate!.Value.Units));
    }

    [TestMethod]
    [DataRow("depth", 64)]
    [DataRow("keyframes", 1000)]
    [DataRow("points", 10_000)]
    [DataRow("formula", 4096)]
    [DataRow("builds", 2000)]
    [DataRow("nodes", 50)]
    public void ATiming_AtALimit_IsRead_AndOneBeyondItIsKept(string what, int limit)
    {
        foreach (int count in new[] { limit, limit + 1 })
        {
            string xml = Fixture(what, count);
            var sink = new CollectingDiagnosticsSink();
            var options = new LoadOptions { Diagnostics = new PowerSharp.Primitives.Diagnostics.DiagnosticsOptions { Sink = sink }, Limits = new ResourceLimits { MaxTimingNodes = what == "nodes" ? limit : 20_000 } };
            using var presentation = Presentation.Load(AnimationDeck.Build(xml, shapes: ShapeXml), options);

            Assert.AreEqual(count > limit, presentation.Slides[0].Timing!.IsReadOnly, count.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(count > limit, sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS2008"));
            presentation.Slides[0].Name = "changed";
            Assert.AreEqual(xml, AnimationDeck.Tail(AnimationDeck.Save(presentation), "/ppt/slides/slide1.xml"));
        }
    }

    [TestMethod]
    public async Task Cancellation_StopsTheLoadBetweenTheSlides()
    {
        // The report of the first slide cancels, and the one of the second slide never comes.
        using var source = new CancellationTokenSource();
        string damaged = Timing(Par("id=\"2\" dur=\"soon\""));
        var sink = new CancellingSink(source);
        byte[] package = AnimationDeck.Build(damaged, damaged);

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            using Presentation presentation = await Presentation.LoadAsync(new MemoryStream(package), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink }, MaxDegreeOfParallelism = 1 }, source.Token);
        });
        Assert.AreEqual(1, sink.Count);
    }

    private static string Fixture(string what, int count)
    {
        switch (what)
        {
            case "depth":
                // The root is the first level.
                return "<p:timing><p:tnLst>" + string.Concat(Enumerable.Repeat("<p:par><p:cTn><p:childTnLst>", count - 1)) + "<p:par><p:cTn/></p:par>" + string.Concat(Enumerable.Repeat("</p:childTnLst></p:cTn></p:par>", count - 1)) + "</p:tnLst></p:timing>";
            case "keyframes":
                return Timing(Behavior("anim", string.Empty, "<p:tavLst>" + string.Concat(Enumerable.Repeat("<p:tav tm=\"0\"/>", count)) + "</p:tavLst>"));
            case "points":
                return Timing(Behavior("animMotion", " path=\"M 0 0" + string.Concat(Enumerable.Repeat(" L 0 0", count - 1)) + "\"", string.Empty));
            case "formula":
                return Timing(Behavior("anim", string.Empty, "<p:tavLst><p:tav tm=\"0\" fmla=\"" + new string('1', count) + "\"/></p:tavLst>"));
            case "builds":
                return Timing(string.Empty, "<p:bldLst>" + string.Concat(Enumerable.Range(0, count).Select(static i => "<p:bldP spid=\"2\" grpId=\"" + i.ToString(CultureInfo.InvariantCulture) + "\"/>")) + "</p:bldLst>");
            default:
                return Timing(string.Concat(Enumerable.Range(2, count - 1).Select(static i => Par("id=\"" + i.ToString(CultureInfo.InvariantCulture) + "\"").Replace("></p:cTn>", "/>", StringComparison.Ordinal))));
        }
    }

    private sealed class CancellingSink(CancellationTokenSource source) : IDiagnosticsSink
    {
        public int Count { get; private set; }

        public bool IsEnabled(DiagnosticSeverity severity)
        {
            return true;
        }

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            if (diagnostic.Code.ToString() == "PS2003")
            {
                Count++;
                source.Cancel();
            }

            return default;
        }
    }
}
