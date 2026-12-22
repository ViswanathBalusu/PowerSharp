// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Objects;
using static PowerSharp.Tests.Agent.Operations.Objects.ObjectKit;
using PowerSharp.Objects;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.Objects.ObjectFixture;

namespace PowerSharp.Tests.Agent.Operations.Objects;

/// <summary>Tests of addZoom, setZoomOptions, setZoomTarget and setSummaryZoomSections (T15.18.02, FR-MED-415).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-415")]
public sealed class ZoomOperationTests
{
    private static JsonElement Json(string text)
    {
        return JsonElement.Parse(text);
    }

    private static AddZoomOperation Add(ObjectFixture deck, ZoomKind kind)
    {
        string target = kind switch
        {
            ZoomKind.Slide => "\"" + ElementRef.Of(deck.Other) + "\"",
            ZoomKind.Section => "\"" + SectionRef(2) + "\"",
            _ => "[\"" + SectionRef(1) + "\",\"" + SectionRef(2) + "\"]",
        };
        return new AddZoomOperation { Parent = deck.Parent, Kind = kind, Target = Json(target), Bounds = Box(0, 0, 4_000_000, 2_000_000) };
    }

    private static string Added<T>(ObjectFixture deck, ZoomKind kind)
        where T : PowerSharp.Shapes.Shape
    {
        _ = Kit.Apply(deck.Presentation, Add(deck, kind)).Applied();
        return ElementRef.Of(deck.Single<T>()).ToString();
    }

    [TestMethod]
    public void Add_EachKind()
    {
        var deck = new ObjectFixture();

        _ = Kit.Apply(deck.Presentation, Add(deck, ZoomKind.Slide) with { ReturnToParent = true, TransitionDuration = 250 }).Applied();
        _ = Kit.Apply(deck.Presentation, Add(deck, ZoomKind.Section) with { Image = Picture }).Applied();
        _ = Kit.Apply(deck.Presentation, Add(deck, ZoomKind.Summary)).Applied();

        SlideZoomFrame slide = deck.Single<SlideZoomFrame>();
        Assert.AreSame(deck.Other, slide.Target);
        Assert.IsTrue(slide.ReturnToParent);
        Assert.AreEqual(250, slide.TransitionDuration.TotalMilliseconds);
        Assert.AreEqual(ZoomImageKind.Cover, deck.Single<SectionZoomFrame>().ImageKind);
        Assert.AreEqual("First,Second", string.Join(",", deck.Single<SummaryZoomFrame>().Items.Select(static item => item.Target.Name)));
    }

    [TestMethod]
    public void Add_Errors()
    {
        var deck = new ObjectFixture();

        Assert.AreEqual("PSA1507", deck.SingleError(Add(deck, ZoomKind.Slide) with { Target = Json("\"slide:9999\"") }).Code);
        Assert.AreEqual("PSA1507", deck.SingleError(Add(deck, ZoomKind.Section) with { Target = Json("\"section:77\"") }).Code);
        Assert.AreEqual("PSA1508", deck.SingleError(Add(deck, ZoomKind.Summary) with { Target = Json("[]") }).Code);
        Assert.AreEqual("PSA1514", deck.SingleError(Add(deck, ZoomKind.Slide) with { Layout = SummaryZoomLayout.Grid }).Code);
    }

    [TestMethod]
    public void Options_ItemOrAll_AndRefreshWarns()
    {
        var deck = new ObjectFixture();
        string target = Added<SummaryZoomFrame>(deck, ZoomKind.Summary);
        SummaryZoomFrame zoom = deck.Single<SummaryZoomFrame>();

        _ = Kit.Apply(deck.Presentation, new SetZoomOptionsOperation { Target = target, Item = 1, ReturnToParent = true }).Applied();
        Assert.IsFalse(zoom.Items[0].ReturnToParent);
        Assert.IsTrue(zoom.Items[1].ReturnToParent);

        ApplyResult result = Kit.Apply(deck.Presentation, new SetZoomOptionsOperation { Target = target, ShowBackground = false, RefreshImage = true }).Applied().Result;
        Assert.IsTrue(zoom.Items.All(static item => !item.ShowBackground));
        Assert.IsTrue(result.Operations.SelectMany(static o => o.Diagnostics).Any(static d => d.Code == "PSA1516"));
        Assert.AreEqual("PSA1514", deck.SingleError(new SetZoomOptionsOperation { Target = target, Item = 2 }).Code);
    }

    [TestMethod]
    public void Target_ChangesAndErrors()
    {
        var deck = new ObjectFixture();
        string target = Added<SectionZoomFrame>(deck, ZoomKind.Section);

        _ = Kit.Apply(deck.Presentation, new SetZoomTargetOperation { Target = target, Section = SectionRef(1) }).Applied();

        Assert.AreSame(deck.First, deck.Single<SectionZoomFrame>().Target);
        Assert.AreEqual("PSA1514", deck.SingleError(new SetZoomTargetOperation { Target = target, Slide = ElementRef.Of(deck.Other).ToString() }).Code);
        Assert.AreEqual("PSA1507", deck.SingleError(new SetZoomTargetOperation { Target = target, Section = "section:9" }).Code);
    }

    [TestMethod]
    public void Sections_SetsOrderAndKeepsSettings()
    {
        var deck = new ObjectFixture();
        string target = Added<SummaryZoomFrame>(deck, ZoomKind.Summary);
        SummaryZoomFrame zoom = deck.Single<SummaryZoomFrame>();
        zoom.Items[1].ReturnToParent = true;

        _ = Kit.Apply(deck.Presentation, new SetSummaryZoomSectionsOperation { Target = target, Sections = [SectionRef(2), SectionRef(1)] }).Applied();

        Assert.AreEqual("Second True,First False", string.Join(",", zoom.Items.Select(static item => item.Target.Name + " " + item.ReturnToParent)));
        _ = Kit.Apply(deck.Presentation, new SetSummaryZoomSectionsOperation { Target = target, Sections = [SectionRef(1)] }).Applied();
        Assert.AreEqual("First", zoom.Items.Single().Target.Name);
        Assert.AreEqual("PSA1508", deck.SingleError(new SetSummaryZoomSectionsOperation { Target = target, Sections = [] }).Code);
    }

    [TestMethod]
    public void Apply_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => Add(deck, ZoomKind.Slide));
        DryRunUndoAndRollback(static deck => Add(deck, ZoomKind.Summary));
    }

    [TestMethod]
    public void Change_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => new SetZoomOptionsOperation { Target = Added<SlideZoomFrame>(deck, ZoomKind.Slide), ReturnToParent = true });
        DryRunUndoAndRollback(static deck => new SetZoomTargetOperation { Target = Added<SectionZoomFrame>(deck, ZoomKind.Section), Section = SectionRef(1) });
        DryRunUndoAndRollback(static deck => new SetSummaryZoomSectionsOperation { Target = Added<SummaryZoomFrame>(deck, ZoomKind.Summary), Sections = [SectionRef(2), SectionRef(1)] });
    }
}
