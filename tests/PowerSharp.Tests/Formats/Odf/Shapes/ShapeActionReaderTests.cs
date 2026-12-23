// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Shapes;

/// <summary>Links, click actions and locks (T23.05.07, FR-ODP-128, FR-ODP-129, FR-ODP-131).</summary>
[TestClass]
public sealed class ShapeActionReaderTests
{
    private const string Rect = "<draw:rect svg:width=\"1cm\" svg:height=\"1cm\"/>";

    private static Shape Listen(OdfReadRun run, string attributes, string children = "", string eventName = "dom:click")
    {
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master);
        _ = run.ReadContent(
            "<draw:page draw:name=\"first\" draw:master-page-name=\"Default\"><draw:rect svg:width=\"1cm\" svg:height=\"1cm\"><office:event-listeners><presentation:event-listener script:event-name=\""
            + eventName + "\" " + attributes + ">" + children + "</presentation:event-listener></office:event-listeners></draw:rect></draw:page>"
            + "<draw:page draw:name=\"last one\" draw:master-page-name=\"Default\"/>");
        return run.Presentation.Slides[0].Shapes.Shapes[0];
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-129")]
    [DataRow("next-page", HyperlinkActionType.NextSlide)]
    [DataRow("previous-page", HyperlinkActionType.PreviousSlide)]
    [DataRow("first-page", HyperlinkActionType.FirstSlide)]
    [DataRow("last-page", HyperlinkActionType.LastSlide)]
    [DataRow("last-visited-page", HyperlinkActionType.LastViewedSlide)]
    [DataRow("stop", HyperlinkActionType.EndShow)]
    public void FixedActions_Map(string action, HyperlinkActionType expected)
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(expected, Listen(run, "presentation:action=\"" + action + "\"").ClickAction!.ActionType);
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-129")]
    [DataRow("#last one")]
    [DataRow("#last%20one")]
    public void Show_APageThatComesLater_IsALinkToItsSlide(string href)
    {
        using var run = new OdfReadRun();
        Hyperlink action = Listen(run, "presentation:action=\"show\" xlink:href=\"" + href + "\"").ClickAction!;
        Assert.AreSame(run.Presentation.Slides[1], action.TargetSlide);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-129")]
    public void Show_AnUnknownPage_IsReportedAndKeepsItsTarget()
    {
        using var run = new OdfReadRun();
        Hyperlink action = Listen(run, "presentation:action=\"show\" xlink:href=\"#nowhere\"").ClickAction!;
        Assert.AreEqual("#nowhere", action.Url);
        Assert.AreEqual(1, run.Count("PS2306"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-129")]
    public void ShowExternal_Execute_AndVerb_KeepTheirTargets()
    {
        using var show = new OdfReadRun();
        Assert.AreEqual("https://example.com/", Listen(show, "presentation:action=\"show\" xlink:href=\"https://example.com/\"").ClickAction!.Url);

        using var execute = new OdfReadRun();
        Hyperlink program = Listen(execute, "presentation:action=\"execute\" xlink:href=\"tool.exe\"").ClickAction!;
        Assert.AreEqual(HyperlinkActionType.Program, program.ActionType);
        Assert.AreEqual("tool.exe", program.Path);

        using var verb = new OdfReadRun();
        Assert.AreEqual(2, Listen(verb, "presentation:action=\"verb\" presentation:verb=\"2\"").ClickAction!.OleVerb);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-129")]
    public void Sound_IsASoundWithoutAnAction()
    {
        // The smallest wave file: one sample of silence.
        byte[] wav = [.. "RIFF"u8, 37, 0, 0, 0, .. "WAVEfmt "u8, 16, 0, 0, 0, 1, 0, 1, 0, 0x40, 0x1F, 0, 0, 0x40, 0x1F, 0, 0, 1, 0, 8, 0, .. "data"u8, 1, 0, 0, 0, 128];
        using var run = new OdfReadRun();
        run.Document.SoundLookup = href => href == "Media/a.wav" ? HyperlinkSound.FromWav("a", wav) : null;
        Hyperlink action = Listen(run, "presentation:action=\"sound\"", "<presentation:sound xlink:href=\"Media/a.wav\"/>").ClickAction!;
        Assert.AreEqual(HyperlinkActionType.NoAction, action.ActionType);
        Assert.AreEqual("a", action.Sound!.Name);

        using var missing = new OdfReadRun();
        Shape shape = Listen(missing, "presentation:action=\"next-page\"", "<presentation:sound xlink:href=\"Media/a.wav\"/>");
        Assert.AreEqual(HyperlinkActionType.NextSlide, shape.ClickAction!.ActionType);
        Assert.IsTrue(shape.Preserved.Any(static p => p.LocalName == "sound"));
        Assert.AreEqual(1, missing.Count("PS2325"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-129")]
    [DataRow("hide", "dom:click", "PS2325")]
    [DataRow("fade-out", "dom:click", "PS2325")]
    [DataRow("none", "dom:click", "PS2325")]
    [DataRow("explode", "dom:click", "PS2308")]
    [DataRow("execute", "dom:click", "PS2308")]
    [DataRow("next-page", "dom:mouseover", "PS2325")]
    public void OtherListeners_ArePreservedWithoutAnAction(string action, string eventName, string code)
    {
        using var run = new OdfReadRun();
        Shape shape = Listen(run, "presentation:action=\"" + action + "\"", eventName: eventName);
        Assert.IsNull(shape.ClickAction);
        Assert.IsTrue(shape.Preserved.Any(static p => p.LocalName == "event-listener"));
        Assert.AreEqual(1, run.Count(code));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-128")]
    public void LinkAroundShapes_IsTheirClickAction()
    {
        using var run = new OdfReadRun();
        Slide slide = run.ReadShapes("<draw:a xlink:href=\"https://example.com/\" office:title=\"Tip\" office:target-frame-name=\"_blank\">" + Rect + "</draw:a>" + Rect);
        Hyperlink link = slide.Shapes.Shapes[0].ClickAction!;
        Assert.AreEqual("https://example.com/", link.Url);
        Assert.AreEqual("Tip", link.Tooltip);
        Assert.AreEqual("_blank", link.TargetFrame);
        Assert.IsNull(slide.Shapes.Shapes[1].ClickAction);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-131")]
    [DataRow("position", ShapeLockFlags.Move)]
    [DataRow("size", ShapeLockFlags.Resize)]
    [DataRow("content", ShapeLockFlags.EditText)]
    [DataRow("position size content", ShapeLockFlags.Move | ShapeLockFlags.Resize | ShapeLockFlags.EditText)]
    [DataRow("none", ShapeLockFlags.None)]
    public void Protect_IsLocks(string protect, ShapeLockFlags locks)
    {
        using var run = new OdfReadRun();
        Slide slide = run.ReadShapes(
            "<draw:rect draw:style-name=\"p\" svg:width=\"1cm\" svg:height=\"1cm\"/><draw:line draw:style-name=\"p\" svg:x1=\"0cm\" svg:y1=\"0cm\" svg:x2=\"1cm\" svg:y2=\"1cm\"/>",
            "<style:style style:name=\"p\" style:family=\"graphic\"><style:graphic-properties style:protect=\"" + protect + "\"/></style:style>");
        Assert.AreEqual(locks, slide.Shapes.Shapes[0].Locks);

        // A line has no text to lock.
        Assert.AreEqual(locks & ~ShapeLockFlags.EditText, slide.Shapes.Shapes[1].Locks);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("SR-ODP-030")]
    public void ActionTable_ReverseIsTheLeftInverse()
    {
        foreach (string name in OdfActionMap.Names)
        {
            Assert.IsTrue(OdfActionMap.TryGet(name, out OdfActionKind kind, out Hyperlink? action));
            if (kind == OdfActionKind.Fixed)
            {
                Assert.AreEqual(name, OdfActionMap.GetName(action!.ActionType));
            }
        }

        Assert.AreEqual("show", OdfActionMap.GetName(HyperlinkActionType.Slide));
        Assert.AreEqual("execute", OdfActionMap.GetName(HyperlinkActionType.Program));
        Assert.AreEqual("verb", OdfActionMap.GetName(HyperlinkActionType.OleVerb));
        Assert.IsNull(OdfActionMap.GetName(HyperlinkActionType.Macro));
        for (int i = 0; i < GluePointMap.DefaultCount; i++)
        {
            Assert.AreEqual(i, GluePointMap.FromRectangleSite(GluePointMap.ToRectangleSite(i)));
        }
    }
}
