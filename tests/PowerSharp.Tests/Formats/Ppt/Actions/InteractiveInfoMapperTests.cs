// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;

namespace PowerSharp.Tests.Formats.Ppt.Actions;

/// <summary>Tests the table of spec 22 section 5.6 (T22.12.01, FR-PPT-190, FR-PPT-195).</summary>
[TestClass]
public sealed class InteractiveInfoMapperTests
{
    [TestMethod]
    [DataRow(1, HyperlinkActionType.NextSlide)]
    [DataRow(2, HyperlinkActionType.PreviousSlide)]
    [DataRow(3, HyperlinkActionType.FirstSlide)]
    [DataRow(4, HyperlinkActionType.LastSlide)]
    [DataRow(5, HyperlinkActionType.LastViewedSlide)]
    [DataRow(6, HyperlinkActionType.EndShow)]
    public void Map_Jump(int jump, HyperlinkActionType expected)
    {
        using var deck = new ActionDeck();

        Assert.AreEqual(expected, deck.Map(ActionDeck.Info(3, jump: jump))!.ActionType);
        Assert.IsEmpty(deck.Codes);
    }

    [TestMethod]
    [DataRow(0, HyperlinkActionType.NextSlide)]
    [DataRow(1, HyperlinkActionType.PreviousSlide)]
    [DataRow(2, HyperlinkActionType.FirstSlide)]
    [DataRow(3, HyperlinkActionType.LastSlide)]
    [DataRow(6, HyperlinkActionType.CustomShow)]
    [DataRow(7, HyperlinkActionType.Slide)]
    [DataRow(8, HyperlinkActionType.Url)]
    [DataRow(9, HyperlinkActionType.OpenPresentation)]
    [DataRow(10, HyperlinkActionType.OpenFile)]
    public void Map_Hyperlink(int kind, HyperlinkActionType expected)
    {
        using var deck = new ActionDeck();
        _ = deck.AddHyperlink(1, null, "target", kind == 6 ? "Short" : "257,2,Two");

        Assert.AreEqual(expected, deck.Map(ActionDeck.Info(4, hyperlink: 1, kind: kind))!.ActionType);
    }

    [TestMethod]
    [DataRow(1, HyperlinkActionType.Macro)]
    [DataRow(2, HyperlinkActionType.Program)]
    [DataRow(5, HyperlinkActionType.OleVerb)]
    [DataRow(6, HyperlinkActionType.StartStopMedia)]
    [DataRow(7, HyperlinkActionType.CustomShow)]
    public void Map_SpecialAction(int action, HyperlinkActionType expected)
    {
        using var deck = new ActionDeck();

        Assert.AreEqual(expected, deck.Map(ActionDeck.Info(action, name: "Short"))!.ActionType);
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(3, 0)]
    [DataRow(3, 7)]
    [DataRow(99, 0)]
    public void Map_NoActionAndUnknownValues_GiveNothing(int action, int jump)
    {
        using var deck = new ActionDeck();

        Assert.IsNull(deck.Map(ActionDeck.Info(action, jump: jump)));
        Assert.IsEmpty(deck.Codes);
    }

    [TestMethod]
    public void Map_Sound_IsKeptAlsoWithoutAnAction()
    {
        using var deck = new ActionDeck();
        var sound = HyperlinkSound.FromWav("tick.wav", new byte[] { 1, 2, 3 });
        deck.Sounds.Add(5, sound);

        Hyperlink alone = deck.Map(ActionDeck.Info(0, sound: 5))!;
        Hyperlink jump = deck.Map(ActionDeck.Info(3, sound: 5, jump: 1, flags: 3))!;

        Assert.AreEqual(HyperlinkActionType.NoAction, alone.ActionType);
        Assert.AreEqual(sound, alone.Sound);
        Assert.AreEqual(HyperlinkActionType.NextSlide, jump.ActionType);
        Assert.AreEqual(sound, jump.Sound);
        Assert.IsTrue(jump.HighlightClick);
        Assert.IsFalse(jump.EndSounds, "fStopSound is ignored when there is a sound.");
        Assert.IsNull(deck.Map(ActionDeck.Info(0, sound: 6)));
    }

    [TestMethod]
    [DataRow(1, true, false)]
    [DataRow(2, false, true)]
    [DataRow(3, true, true)]
    [DataRow(8, false, false)]
    public void Map_Flags(int flags, bool highlight, bool endSounds)
    {
        using var deck = new ActionDeck();

        Hyperlink link = deck.Map(ActionDeck.Info(3, jump: 1, flags: flags))!;

        Assert.AreEqual(highlight, link.HighlightClick);
        Assert.AreEqual(endSounds, link.EndSounds);
    }

    [TestMethod]
    public void Map_TruncatedOrMissingAtom_GivesNothing()
    {
        using var deck = new ActionDeck();

        Assert.IsNull(deck.Map(PptRecords.Container(0x0FF2, 0)));
        Assert.IsNull(deck.Map(PptRecords.Container(0x0FF2, 0, PptRecords.Atom(0x0FF3, new byte[15]))));
    }

    [TestMethod]
    public void Load_ClickAndHoverActionsOfAShape()
    {
        var deck = new PptDeck();
        byte[] actions = PptRecords.Join(ActionDeck.Info(3, jump: 1), ActionDeck.Info(3, jump: 4, instance: 1));
        deck.AddSlide(
            256, PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7), null, PptDeck.Drawing(PptDeck.Shape(2050, 0, 0, 900, 900, clientData: actions), PptDeck.Shape(2051, 0, 0, 900, 900)));

        using Presentation presentation = deck.Load();

        Shape[] shapes = [.. presentation.Slides[0].Shapes.Shapes];
        Assert.AreEqual(Hyperlink.NextSlide, shapes[0].ClickAction);
        Assert.AreEqual(Hyperlink.LastSlide, shapes[0].HoverAction);
        Assert.IsNull(shapes[1].ClickAction);
        Assert.IsNull(shapes[1].HoverAction);
    }

    [TestMethod]
    [TestCategory("Corpus")]
    public void Load_LinksDeck_MatchesTheConversionOfPowerPoint()
    {
        using Presentation actual = PptCorpus.Load("ppt-links");
        using Presentation expected = PptCorpus.Load("ppt-links-converted");

        string[] links = [.. actual.Hyperlinks.Select(Describe)];

        Assert.IsGreaterThan(25, links.Length);
        CollectionAssert.AreEqual(expected.Hyperlinks.Select(Describe).ToArray(), links);
    }

    private static string Describe(HyperlinkUse use)
    {
        Hyperlink link = use.Value;
        string owner = use.Container is Shape shape ? shape.Name : ((Run)use.Container).Text;
        return string.Join(
            '|',
            owner,
            use.Trigger,
            link.ActionType,
            link.Url,
            link.TargetSlide?.PageId,
            link.Path,
            link.SlideIndexInTarget,
            link.MacroName,
            link.OleVerb,
            link.TargetCustomShow?.Name,
            link.ReturnAfterCustomShow,
            link.Tooltip,
            link.HighlightClick,
            link.EndSounds,
            link.Sound?.Name);
    }
}
