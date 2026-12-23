// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations.Objects;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Objects;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.Objects.ObjectFixture;
using static PowerSharp.Tests.Agent.Operations.Objects.ObjectKit;

namespace PowerSharp.Tests.Agent.Operations.Objects;

/// <summary>Tests of deleteElement for controls and summary zoom items (T15.18.07, FR-MED-420).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-420")]
public sealed class DeleteObjectTests
{
    private static SummaryZoomFrame Summary(ObjectFixture deck)
    {
        _ = Kit.Apply(deck.Presentation, new AddZoomOperation { Parent = deck.Parent, Kind = ZoomKind.Summary, Target = JsonElement.Parse("[\"section:1\",\"section:2\"]"), Bounds = Box(0, 0, 9000000, 5000000) }).Applied();
        return deck.Single<SummaryZoomFrame>();
    }

    private static void AddControl(ObjectFixture deck, int count)
    {
        for (int i = 0; i < count; i++)
        {
            _ = Kit.Apply(deck.Presentation, new AddActiveXControlOperation { Parent = deck.Parent, Kind = ActiveXControlKind.WindowsMediaPlayer, Bounds = Box(0, 0, 100, 100), AllowActiveX = true }).Applied();
        }
    }

    [TestMethod]
    public void Controls_AreRemoved_ByTheirPositionsBeforeTheBatch()
    {
        var deck = new ObjectFixture();
        AddControl(deck, 3);
        ActiveXControl kept = deck.Slide.Controls[1];

        _ = Kit.Apply(deck.Presentation, new DeleteElementOperation { Targets = [deck.Parent + "/control:1", deck.Parent + "/control:3"] }).Applied();

        Assert.AreEqual(1, deck.Slide.Controls.Count);
        Assert.AreSame(kept, deck.Slide.Controls[0]);
    }

    [TestMethod]
    public void ZoomItem_IsRemoved_AndTheLastTakesTheZoom()
    {
        var deck = new ObjectFixture();
        SummaryZoomFrame zoom = Summary(deck);
        string item = ElementRef.Of(zoom.Items[0]).ToString();

        _ = Kit.Apply(deck.Presentation, new DeleteElementOperation { Targets = [item] }).Applied();

        Assert.AreEqual(1, zoom.Items.Count);
        Assert.AreSame(deck.Second, zoom.Items[0].Target);

        _ = Kit.Apply(deck.Presentation, new DeleteElementOperation { Targets = [item] }).Applied();

        Assert.AreEqual(0, deck.Slide.Shapes.Shapes.OfType<SummaryZoomFrame>().Count());
    }
}
