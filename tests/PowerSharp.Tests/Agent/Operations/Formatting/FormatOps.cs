// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent.Operations.Formatting;

/// <summary>
/// The deck that the tests of the formatting operations share: slide 1 with <c>S</c> (a styled auto shape), <c>C</c> (a connector), <c>G</c> (a group holding <c>K</c>), <c>P</c> (a picture) and <c>T</c> (a table).
/// <c>@S</c>, <c>@C</c>, <c>@G</c>, <c>@K</c>, <c>@P</c>, <c>@T</c>, <c>@L</c> (the slide) and <c>@M</c> (the master) in JSON stand for their refs.
/// </summary>
internal static class FormatOps
{
    private const string Xfrm = "<a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"2000000\" cy=\"1000000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>";

    private const string Style = "<p:style><a:lnRef idx=\"2\"><a:schemeClr val=\"accent1\"/></a:lnRef><a:fillRef idx=\"1\"><a:schemeClr val=\"accent2\"/></a:fillRef>"
        + "<a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef><a:fontRef idx=\"minor\"><a:schemeClr val=\"lt1\"/></a:fontRef></p:style>";

    private static readonly byte[] s_raw = ObjectDecks.WithShapes(
        ObjectDecks.Plain(out _, out _),
        "<p:sp><p:nvSpPr><p:cNvPr id=\"40\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>" + Xfrm + "</p:spPr>" + Style + "</p:sp>"
        + "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"41\" name=\"C\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr>" + Xfrm + "</p:spPr></p:cxnSp>"
        + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"42\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"2000000\" cy=\"1000000\"/>"
        + "<a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"2000000\" cy=\"1000000\"/></a:xfrm></p:grpSpPr>"
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"43\" name=\"K\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>" + Xfrm + "</p:spPr></p:sp></p:grpSp>"
        + "<p:pic><p:nvPicPr><p:cNvPr id=\"44\" name=\"P\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rId9\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr>" + Xfrm + "</p:spPr></p:pic>"
        + "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"45\" name=\"T\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"2000000\" cy=\"400000\"/></p:xfrm>"
        + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl><a:tblPr/><a:tblGrid><a:gridCol w=\"2000000\"/></a:tblGrid><a:tr h=\"400000\"><a:tc><a:txBody><a:bodyPr/><a:p/></a:txBody><a:tcPr/></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>",
        ObjectDecks.Relationship("rId9", ObjectDecks.ImageType, "../media/image9.png"),
        ("ppt/media/image9.png", "image/png", ObjectDecks.Png));

    // The hand-written XML is not as the writer writes it, so the deck of the tests is the one saved after a change that was undone.
    private static readonly byte[] s_package = Canonical(s_raw);

    public static OperationTestKit Kit { get; } = new(new OperationEngine(OperationRegistry.Core));

    private static byte[] Canonical(byte[] package)
    {
        Presentation deck = ObjectDecks.Load(package);
        _ = deck.EnableHistory(HistoryOptions.Default);
        AutoShape shape = deck.Slides[0].Shapes.Shapes.OfType<AutoShape>().First();
        var engine = new OperationEngine(OperationRegistry.Core);
        ApplyResult result = engine.ApplyJson(deck, "{ \"ops\": [ { \"op\": \"setFill\", \"targets\": [ \"" + ElementRef.Of(shape) + "\" ], \"fill\": \"accent1\" } ] }");
        Assert.AreEqual(ApplyStatus.Applied, result.Status, Describe(result));
        _ = deck.History!.Undo();
        return ObjectDecks.Save(deck);
    }

    public static Presentation Deck()
    {
        return ObjectDecks.Load(s_package);
    }

    public static Shape ShapeOf(Presentation deck, string name)
    {
        return Find(deck.Slides[0].Shapes.Shapes, name) ?? throw new AssertFailedException("No shape " + name);
    }

    public static string Json(string json)
    {
        using Presentation deck = Deck();
        string slide = ElementRef.Of(deck.Slides[0]).ToString();
        string result = json.Replace("@M", ElementRef.Of(deck.Masters[0]).ToString(), StringComparison.Ordinal).Replace("@L", slide, StringComparison.Ordinal);
        foreach (string name in new[] { "S", "C", "G", "K", "P", "T" })
        {
            result = result.Replace("@" + name, ElementRef.Of(ShapeOf(deck, name)).ToString(), StringComparison.Ordinal);
        }

        return result;
    }

    /// <summary>A batch of one operation.</summary>
    public static string Batch(string operation)
    {
        return Json("{ \"ops\": [ " + operation + " ] }");
    }

    /// <summary>
    /// Applies one operation that must succeed, checks that its dry run succeeds and leaves the version, that undo saves the bytes of the unchanged deck and redo the changed ones, and that a batch with a
    /// failing second operation leaves the deck as it was; returns the deck as it is read back after the change.
    /// </summary>
    public static Presentation Run(string operation)
    {
        string batch = Batch(operation);
        byte[] untouched = ObjectDecks.Save(Deck());

        Presentation dry = Deck();
        long version = dry.Version;
        ApplyResult dryResult = Kit.Engine.Apply(dry, Read(operation), ApplyOptions.Default with { DryRun = true });
        Assert.IsEmpty(dryResult.Errors, Describe(dryResult));
        Assert.AreEqual(version, dry.Version);

        Presentation deck = Deck();
        _ = deck.EnableHistory(HistoryOptions.Default);
        ApplyResult result = Kit.Engine.ApplyJson(deck, batch);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, Describe(result));
        Assert.IsNotNull(deck.History!.Undo());
        CollectionAssert.AreEqual(untouched, ObjectDecks.Save(deck), "Undo does not save the original bytes.");

        Presentation changed = Deck();
        _ = Kit.Engine.ApplyJson(changed, batch);
        byte[] saved = ObjectDecks.Save(changed);

        Presentation rolled = Deck();
        ApplyResult failed = Kit.Engine.ApplyJson(rolled, Json("{ \"ops\": [ " + operation + ", { \"op\": \"setFill\", \"targets\": [ \"@T\" ], \"fill\": \"accent1\" } ] }"));
        Assert.AreEqual(ApplyStatus.Rejected, failed.Status, Describe(failed));
        CollectionAssert.AreEqual(untouched, ObjectDecks.Save(rolled), "A rejected batch changed the deck.");
        return ObjectDecks.Load(saved);
    }

    /// <summary>Applies one operation that must be refused with this code, and leaves the version.</summary>
    public static OpError Error(string operation, string code, string? pointer = null)
    {
        Presentation deck = Deck();
        long version = deck.Version;
        ApplyResult result = Kit.Engine.ApplyJson(deck, Batch(operation));
        Assert.AreEqual(ApplyStatus.Rejected, result.Status, Describe(result));
        Assert.AreEqual(version, deck.Version);
        OpError? error = result.Errors.FirstOrDefault(item => item.Code == code);
        Assert.IsNotNull(error, Describe(result));
        Assert.IsFalse(string.IsNullOrEmpty(error.Hint), "The error has no hint.");
        if (pointer is not null)
        {
            StringAssert.EndsWith(error.JsonPointer, pointer, StringComparison.Ordinal);
        }

        return error;
    }

    public static IReadOnlyList<DeckOperation> Read(string operation)
    {
        return RequestReader.Read(Batch(operation), OperationRegistry.Core, null).Request?.Operations ?? throw new AssertFailedException("The request cannot be read: " + operation);
    }

    private static string Describe(ApplyResult result)
    {
        return string.Join("; ", result.Errors.Select(static error => error.Code + " " + error.JsonPointer + " " + error.Message));
    }

    private static Shape? Find(IEnumerable<Shape> shapes, string name)
    {
        foreach (Shape shape in shapes)
        {
            if (shape.Name == name)
            {
                return shape;
            }

            if (shape is GroupShape group && Find(group.Shapes, name) is { } inner)
            {
                return inner;
            }
        }

        return null;
    }
}
