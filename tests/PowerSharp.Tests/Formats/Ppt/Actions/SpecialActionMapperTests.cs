// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;

namespace PowerSharp.Tests.Formats.Ppt.Actions;

/// <summary>Tests macros, programs, OLE verbs, media and custom shows (T22.12.03, FR-PPT-193, FR-PPT-194).</summary>
[TestClass]
public sealed class SpecialActionMapperTests
{
    private static readonly string[] s_unresolved = ["PS2223"];

    [TestMethod]
    public void Map_Macro()
    {
        using var deck = new ActionDeck();

        Assert.AreEqual("Module1.Run", deck.Map(ActionDeck.Info(1, name: "Module1.Run"))!.MacroName);
        Assert.IsNull(deck.Map(ActionDeck.Info(1)));
        Assert.IsNull(deck.Map(ActionDeck.Info(1, name: string.Empty)));
    }

    [TestMethod]
    [DataRow(@"\\server\share\tool.exe", @"file:///\\server\share\tool.exe")]
    [DataRow(@"C:\tool.exe", @"file:///C:\tool.exe")]
    [DataRow("tool.exe", "tool.exe")]
    public void Map_Program(string name, string path)
    {
        using var deck = new ActionDeck();

        Hyperlink link = deck.Map(ActionDeck.Info(2, name: name))!;

        Assert.AreEqual(HyperlinkActionType.Program, link.ActionType);
        Assert.AreEqual(path, link.Path);
    }

    [TestMethod]
    public void Map_OleVerbAndMedia()
    {
        using var deck = new ActionDeck();

        Assert.AreEqual(2, deck.Map(ActionDeck.Info(5, verb: 2))!.OleVerb);
        Assert.AreEqual(Hyperlink.StartStopMedia, deck.Map(ActionDeck.Info(6)));
    }

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(4, true)]
    public void Map_CustomShow(int flags, bool returns)
    {
        using var deck = new ActionDeck();

        Hyperlink link = deck.Map(ActionDeck.Info(7, name: "Short", flags: flags, kind: 6))!;

        Assert.AreSame(deck.Show, link.TargetCustomShow);
        Assert.AreEqual(returns, link.ReturnAfterCustomShow);
    }

    [TestMethod]
    public void Map_MissingCustomShow_ReportsPS2223()
    {
        using var deck = new ActionDeck();

        Assert.IsNull(deck.Map(ActionDeck.Info(7, name: "Gone")));
        CollectionAssert.AreEqual(s_unresolved, deck.Codes);
    }

    [TestMethod]
    public void Load_ProgramsAndMacros_AreFoundByTheRiskReport()
    {
        var file = new PptDeck();
        file.AddSlide(
            256,
            PptDeck.SlideAtom(0x10, PptDeck.MasterId, 7),
            null,
            PptDeck.Drawing(
                PptDeck.Shape(2050, 0, 0, 900, 900, clientData: ActionDeck.Info(2, name: "tool.exe")),
                PptDeck.Shape(2051, 0, 0, 900, 900, clientData: PptRecords.Join(ActionDeck.Info(1, name: "Go", instance: 1), ActionDeck.Info(3, jump: 1)))));

        using Presentation presentation = file.Load();

        HyperlinkUse[] risks = [.. presentation.Hyperlinks.Where(static use => use.Value.Classify() is HyperlinkRisk.Program or HyperlinkRisk.Macro)];
        Shape[] shapes = [.. presentation.Slides[0].Shapes.Shapes];
        Assert.HasCount(2, risks);
        Assert.AreSame(shapes[0], risks[0].Container);
        Assert.AreEqual("tool.exe", risks[0].Value.Path);
        Assert.AreSame(shapes[1], risks[1].Container);
        Assert.AreEqual("Go", risks[1].Value.MacroName);
    }
}
