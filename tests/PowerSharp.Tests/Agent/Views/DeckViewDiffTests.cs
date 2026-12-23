// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>The diff of an applied batch (T38.11.03, FR-AIX-035).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-035")]
public sealed class DeckViewDiffTests
{
    private static Presentation NewDeck(int slides = 1)
    {
        var presentation = Presentation.Create();
        for (int i = 0; i < slides; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
            foreach (string name in new[] { "Box", "Other" })
            {
                AutoShape shape = slide.Shapes.Shapes.AddAutoShape(
                    PresetShape.Rectangle,
                    new Rect2D(new Length(0), new Length(0), new Length(914400), new Length(914400)),
                    name);
                shape.Name = name;
            }
        }

        return presentation;
    }

    private static SetBoundsOperation MoveTo(long x, string target = "slide:256/shape:2")
    {
        return new SetBoundsOperation { Target = target, X = LengthJson.FromEmu(x) };
    }

    [TestMethod]
    public void Changed_HoldsOnlyTheFieldsThatDiffer()
    {
        using Presentation presentation = NewDeck();

        ApplyResult result = presentation.Apply([MoveTo(1219200)]);

        Assert.IsTrue(result.Succeeded);
        DeckViewChange change = Assert.ContainsSingle(result.Diff);
        Assert.AreEqual("slide:256/shape:2", change.Ref.ToString());

        // 1219200 is 10 % of the slide width.
        Assert.AreEqual(
            "{\"bounds\":{\"x\":0,\"y\":0,\"cx\":914400,\"cy\":914400,\"xPct\":0,\"yPct\":0,\"cxPct\":7.5,\"cyPct\":13.33}}",
            change.Before!.Value.GetRawText());
        Assert.AreEqual(
            "{\"bounds\":{\"x\":1219200,\"y\":0,\"cx\":914400,\"cy\":914400,\"xPct\":10,\"yPct\":0,\"cxPct\":7.5,\"cyPct\":13.33}}",
            change.After!.Value.GetRawText());
    }

    [TestMethod]
    public void Deleted_HasTheViewBeforeOnly()
    {
        using Presentation presentation = NewDeck();

        ApplyResult result = presentation.Apply([new DeleteElementOperation { Targets = ["slide:256/shape:3"] }]);

        DeckViewChange change = result.Diff.Single(static c => c.Ref.ToString() == "slide:256/shape:3");
        Assert.IsNull(change.After);
        Assert.Contains("\"name\":\"Other\"", change.Before!.Value.GetRawText());
    }

    [TestMethod]
    public void Created_HasTheViewAfterOnly()
    {
        using Presentation presentation = NewDeck();

        ApplyResult result = presentation.Apply([new DuplicateShapeOperation { Target = "slide:256/shape:2" }]);

        ElementRef created = Assert.ContainsSingle(result.Operations[0].Created);
        DeckViewChange change = result.Diff.Single(c => c.Ref.Equals(created));
        Assert.IsNull(change.Before);
        Assert.Contains("\"ref\":\"" + created + "\"", change.After!.Value.GetRawText());
    }

    [TestMethod]
    public void DryRun_GivesTheSameDiffAndLeavesTheDeck()
    {
        using Presentation presentation = NewDeck();
        long version = presentation.Version;
        string before = presentation.Describe(new DescribeOptions(DetailLevel.Full)).Deck.ToString();

        ApplyResult dry = presentation.Apply([MoveTo(500)], new ApplyOptions(DryRun: true));

        Assert.Contains("\"x\":500,", Assert.ContainsSingle(dry.Diff).After!.Value.GetRawText());
        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual(before, presentation.Describe(new DescribeOptions(DetailLevel.Full)).Deck.ToString());
    }

    [TestMethod]
    public void Diff_LeavesTheDeckAsItWouldBeWithoutIt()
    {
        using Presentation with = NewDeck();
        using Presentation without = NewDeck();
        DeckOperation[] batch =
        [
            MoveTo(500),
            new DeleteElementOperation { Targets = ["slide:256/shape:3"] },
            new DuplicateShapeOperation { Target = "slide:256/shape:2" },
        ];

        ApplyResult a = with.Apply(batch);
        ApplyResult b = without.Apply(batch, new ApplyOptions(ReturnDiff: false));

        Assert.IsTrue(a.Succeeded);
        Assert.IsEmpty(b.Diff);
        Assert.AreEqual(b.VersionAfter, a.VersionAfter);
        Assert.AreEqual(
            WithoutCreationIds(without),
            WithoutCreationIds(with));

        // The next batch still gets a new version number.
        Assert.IsGreaterThan(a.VersionAfter, with.Apply([MoveTo(600)]).VersionAfter);
    }

    // Creation IDs are random.
    private static string WithoutCreationIds(Presentation presentation)
    {
        return System.Text.RegularExpressions.Regex.Replace(presentation.Describe(new DescribeOptions(DetailLevel.Full)).Deck.ToString(), "\"creationId\":(\\d+|\"[^\"]*\"),", string.Empty);
    }

    [TestMethod]
    public void Rejected_HasNoDiff()
    {
        using Presentation presentation = NewDeck();

        ApplyResult result = presentation.Apply([MoveTo(500), MoveTo(1, "slide:256/shape:99")]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.IsEmpty(result.Diff);
    }

    [TestMethod]
    public void Diff_RoundTripsThroughTheResultJson()
    {
        using Presentation presentation = NewDeck();
        var engine = new OperationEngine(OperationRegistry.Core);
        ApplyResult result = engine.Apply(presentation, [MoveTo(500)]);

        var read = ApplyResult.FromJson(result.ToJson(engine.Registry), engine.Registry);

        DeckViewChange change = Assert.ContainsSingle(read.Diff);
        Assert.AreEqual(result.Diff[0].Ref, change.Ref);
        Assert.AreEqual(result.Diff[0].Before!.Value.GetRawText(), change.Before!.Value.GetRawText());
        Assert.AreEqual(result.Diff[0].After!.Value.GetRawText(), change.After!.Value.GetRawText());
    }

    [TestMethod]
    public void Diff_OfOneMoveInATwentySlideDeckIsSmall()
    {
        using Presentation presentation = NewDeck(20);

        DeckViewChange change = Assert.ContainsSingle(presentation.Apply([MoveTo(500)]).Diff);

        // Under 400 bytes, about 100 tokens by the heuristic of spec 38 section 5.3.
        Assert.IsLessThan(400, change.Before!.Value.GetRawText().Length + change.After!.Value.GetRawText().Length);
    }

    [TestMethod]
    public void Diff_HoldsAtMostAHundredElements()
    {
        using Presentation presentation = NewDeck(51);
        var targets = presentation.Slides.SelectMany(static s => new[] { "slide:" + s.Id + "/shape:2", "slide:" + s.Id + "/shape:3" }).ToList();

        ApplyResult result = presentation.Apply([new DeleteElementOperation { Targets = targets }]);

        Assert.IsTrue(result.HasMoreDiff);
        Assert.IsLessThanOrEqualTo(100, result.Diff.Count);
    }

    [TestMethod]
    public void SeveralChangesOfOneRef_ShowTheFirstStateAndTheLast()
    {
        using Presentation presentation = NewDeck();

        ApplyResult result = presentation.Apply([MoveTo(100), MoveTo(200), MoveTo(300)]);

        DeckViewChange change = Assert.ContainsSingle(result.Diff);
        Assert.Contains("\"x\":0,", change.Before!.Value.GetRawText());
        Assert.Contains("\"x\":300,", change.After!.Value.GetRawText());
    }

    [TestMethod]
    public void Deleted_IsTheLayoutViewItHadBefore()
    {
        using Presentation presentation = NewDeck();
        string slide = presentation.Describe(new DescribeOptions(DetailLevel.Layout)).Deck.ToString();

        ApplyResult result = presentation.Apply([MoveTo(0, "slide:256/shape:3"), new DeleteElementOperation { Targets = ["slide:256/shape:3"] }]);

        string before = Assert.ContainsSingle(result.Diff).Before!.Value.GetRawText();
        Assert.Contains(before, slide);
    }

    [TestMethod]
    public void RolledBackOperation_LeavesNoEntryAndTheLaterBeforeIsRight()
    {
        using Presentation presentation = NewDeck();

        // The second operation fails: the batch goes on without it.
        ApplyResult result = presentation.Apply([MoveTo(100), MoveTo(1, "slide:256/shape:99"), MoveTo(200)], new ApplyOptions(Atomic: false));

        Assert.AreEqual(ApplyStatus.Partial, result.Status);
        DeckViewChange change = Assert.ContainsSingle(result.Diff);
        Assert.Contains("\"x\":0,", change.Before!.Value.GetRawText());
        Assert.Contains("\"x\":200,", change.After!.Value.GetRawText());
    }

    [TestMethod]
    public void ConnectorMovedAlong_HasItsViewBefore()
    {
        using Presentation presentation = NewDeck();
        Assert.IsTrue(presentation.Apply([MoveTo(3048000, "slide:256/shape:3")]).Succeeded);
        ApplyResult connected = presentation.Apply(
            [new ConnectShapesOperation { Start = new() { Shape = "slide:256/shape:2" }, End = new() { Shape = "slide:256/shape:3" } }]);
        ElementRef connector = Assert.ContainsSingle(connected.Operations[0].Created);

        // The ends of a new connector are only read, so they are not part of the diff.
        Assert.AreEqual(connector, Assert.ContainsSingle(connected.Diff).Ref);

        ApplyResult moved = presentation.Apply([MoveTo(6096000, "slide:256/shape:3")]);

        DeckViewChange change = moved.Diff.Single(c => c.Ref.Equals(connector));
        Assert.IsNotNull(change.Before);
        Assert.IsNotNull(change.After);
    }

    [TestMethod]
    public void Diff_AdvancesTheVersionAsWithoutIt()
    {
        using Presentation with = NewDeck();
        using Presentation without = NewDeck();
        for (int x = 1; x <= 3; x++)
        {
            ApplyResult a = with.Apply([MoveTo(x)]);
            ApplyResult b = without.Apply([MoveTo(x)], new ApplyOptions(ReturnDiff: false));
            Assert.AreEqual(b.VersionAfter, a.VersionAfter);
        }
    }
}
