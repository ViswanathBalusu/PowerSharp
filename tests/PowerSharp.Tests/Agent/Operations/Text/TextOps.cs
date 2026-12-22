// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent.Operations.Text;

/// <summary>
/// The deck that the tests of the text operations share: slide 1 with <c>B</c> (three paragraphs, the last one with a slide number field), <c>E</c>
/// (a shape without text) and <c>L</c> (a shape whose text is locked). <c>@B</c>, <c>@E</c>, <c>@L</c> <c>@S</c> and <c>@M</c> in JSON stand for the refs of the shapes, the slide and the master.
/// </summary>
internal static class TextOps
{
    private const string Box = "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"3000000\" cy=\"1000000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>";

    private static readonly uint s_slide = Id();

    private static readonly string s_master = Master();

    private static readonly byte[] s_package = ObjectDecks.WithShapes(
        ObjectDecks.Plain(out _, out _),
        "<p:sp><p:nvSpPr><p:cNvPr id=\"40\" name=\"B\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>" + Box + "<p:txBody><a:bodyPr/><a:lstStyle/>"
        + "<a:p><a:pPr algn=\"ctr\"/><a:r><a:rPr lang=\"en-US\" sz=\"2400\" b=\"1\"/><a:t>Revenue </a:t></a:r><a:r><a:rPr lang=\"en-US\" sz=\"2400\" i=\"1\"/><a:t>grew</a:t></a:r><a:endParaRPr lang=\"en-US\" sz=\"2400\"/></a:p>"
        + "<a:p><a:pPr lvl=\"1\"><a:buChar char=\"-\"/></a:pPr><a:r><a:rPr lang=\"en-US\" sz=\"1800\"/><a:t>Costs fell</a:t></a:r></a:p>"
        + "<a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Page </a:t></a:r><a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:rPr lang=\"en-US\"/><a:t>12</a:t></a:fld></a:p>"
        + "</p:txBody></p:sp>"
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"41\" name=\"E\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>" + Box + "</p:sp>"
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"42\" name=\"L\"/><p:cNvSpPr><a:spLocks noTextEdit=\"1\"/></p:cNvSpPr><p:nvPr/></p:nvSpPr>" + Box
        + "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Locked</a:t></a:r></a:p></p:txBody></p:sp>");

    public static OperationTestKit Kit { get; } = new(new OperationEngine(OperationRegistry.Core));

    public static Presentation Deck()
    {
        return ObjectDecks.Load(s_package);
    }

    public static Shape ShapeOf(Presentation deck, string name)
    {
        return deck.Slides[0].Shapes.Shapes.First(shape => shape.Name == name);
    }

    public static TextBody Body(Presentation deck, string name = "B")
    {
        return ((ITextBodyOwner)ShapeOf(deck, name)).TextBody!;
    }

    public static string Json(string json)
    {
        string slide = FormattableString.Invariant($"slide:{s_slide}");
        return json.Replace("@M", s_master, StringComparison.Ordinal).Replace("@B", slide + "/shape:40", StringComparison.Ordinal).Replace("@E", slide + "/shape:41", StringComparison.Ordinal)
            .Replace("@L", slide + "/shape:42", StringComparison.Ordinal).Replace("@S", slide, StringComparison.Ordinal);
    }

    /// <summary>
    /// Runs one operation from JSON and checks that its dry run says the same and changes nothing, that the typed calls save the same bytes, that
    /// undo gives the slide back and that redo gives the result again. It returns the result.
    /// </summary>
    public static ApplyResult Same(string json, Action<Presentation> typed, ApplyOptions? options = null)
    {
        options ??= ApplyOptions.Default;
        string batch = Json(json);
        OperationEngine engine = Kit.Engine;

        Presentation deck = Deck();
        string untouched = Snapshot(deck);
        long version = deck.Version;
        IReadOnlyList<DeckOperation> operations = Read(json);
        ApplyResult dry = engine.Apply(deck, operations, options with { DryRun = true });
        Assert.AreEqual(untouched, Snapshot(deck));
        Assert.AreEqual(version, deck.Version);

        deck = Deck();
        _ = deck.EnableHistory(PowerSharp.AgentInterface.History.HistoryOptions.Default);
        ApplyResult result = options == ApplyOptions.Default ? engine.ApplyJson(deck, batch) : engine.Apply(deck, operations, options);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Code + " " + error.JsonPointer + " " + error.Message)));
        Assert.IsEmpty(dry.Errors, string.Join("; ", dry.Errors.Select(static error => error.Code + " " + error.JsonPointer + " " + error.Message)));
        CollectionAssert.AreEqual(Describe(result), Describe(dry));
        byte[] applied = ObjectDecks.Save(deck);

        Presentation other = Deck();
        typed(other);
        byte[] expected = ObjectDecks.Save(other);
        Assert.AreEqual(ObjectDecks.Text(expected, ObjectDecks.Slide1), ObjectDecks.Text(applied, ObjectDecks.Slide1));
        CollectionAssert.AreEqual(expected, applied, "The operation and the typed calls save different bytes.");

        // Saving can fill caches of the model, so undo runs on a deck that was not saved.
        deck = Deck();
        _ = deck.EnableHistory(PowerSharp.AgentInterface.History.HistoryOptions.Default);
        string before = Snapshot(deck);
        _ = engine.Apply(deck, operations, options);
        string after = Snapshot(deck);
        Assert.IsNotNull(deck.History!.Undo());
        Assert.AreEqual(before, Snapshot(deck));
        Assert.IsNotNull(deck.History.Redo());
        Assert.AreEqual(after, Snapshot(deck));
        return result;
    }

    /// <summary>Runs one operation that must be refused with one error, and leaves the deck as it is.</summary>
    public static OpError Error(string json, string code, string? path = null)
    {
        Presentation deck = Deck();
        long version = deck.Version;
        ApplyResult result = Kit.Engine.ApplyJson(deck, Json(json));
        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual(version, deck.Version);
        Assert.HasCount(1, result.Errors, string.Join("; ", result.Errors.Select(static error => error.Code + " " + error.JsonPointer + " " + error.Message)));
        OpError error = result.Errors[0];
        Assert.AreEqual(code, error.Code, error.Message);
        Assert.IsFalse(string.IsNullOrEmpty(error.Hint), "The error has no hint.");
        if (path is not null)
        {
            StringAssert.EndsWith(error.JsonPointer, path, StringComparison.Ordinal);
        }

        return error;
    }

    /// <summary>Like <see cref="Error"/> for a request that the schema refuses too, so it goes to the validator as typed operations.</summary>
    public static OpError TypedError(string json, string code)
    {
        Presentation deck = Deck();
        DeckOperation operation = Read(json)[0];
        ApplyResult result = Kit.Engine.Apply(deck, [operation]);
        Assert.HasCount(1, result.Errors, string.Join("; ", result.Errors.Select(static error => error.Code + " " + error.JsonPointer + " " + error.Message)));
        Assert.AreEqual(code, result.Errors[0].Code, result.Errors[0].Message);
        Assert.IsFalse(string.IsNullOrEmpty(result.Errors[0].Hint), "The error has no hint.");
        return result.Errors[0];
    }

    /// <summary>The operations of a request.</summary>
    public static IReadOnlyList<DeckOperation> Read(string json)
    {
        return RequestReader.Read(Json(json), OperationRegistry.Core, null).Request?.Operations ?? throw new AssertFailedException("The request cannot be read.");
    }

    /// <summary>Marks slide 1 and the master as changed without changing them, so that they are written anew.</summary>
    public static Presentation Touch(Presentation deck)
    {
        _ = Kit.Engine.Apply(deck, Read("""
            { "ops": [ { "op": "setAltText", "target": "@B", "altText": "x" }, { "op": "setTextStyle", "target": "@M", "style": "body", "level": 1, "run": { "size": 9 } } ] }
            """), ApplyOptions.Default with { DryRun = true });
        return deck;
    }

    public static string[] Describe(ApplyResult result)
    {
        return
        [
            .. result.Operations.Select(static item => string.Join(",", item.Created) + "|" + string.Join(",", item.Changed) + "|" + string.Join(",", item.Deleted)),
            .. result.Operations.SelectMany(static item => item.Diagnostics).Select(static diagnostic => diagnostic.Code),
        ];
    }

    private static string Snapshot(Presentation deck)
    {
        return string.Join("\n", deck.Slides.SelectMany(static slide => slide.Shapes.Shapes).Select(static shape => shape.Name + "=" + Snapshot((shape as ITextBodyOwner)?.TextBody)));
    }

    private static string Snapshot(TextBody? body)
    {
        return body is null
            ? "none"
            : body.Properties.InsetLeft + " " + body.Properties.Anchor + " " + body.Properties.Autofit + " " + string.Join(" / ", body.Paragraphs.Select(static paragraph =>
                paragraph.Properties.Level + " " + paragraph.Properties.Alignment + " " + paragraph.Properties.Bullet + " " + string.Join(",", paragraph.Properties.TabStops ?? []) + " "
                + string.Join(" + ", paragraph.Items.Select(static item => item.GetType().Name + ":" + Describe(PropertiesOf(item)))) + " " + AgentText.GetText(paragraph)));
    }

    /// <summary>The run properties of an item of a paragraph.</summary>
    public static RunProperties Properties(this Paragraph paragraph, int item)
    {
        return PropertiesOf(paragraph.Items[item])!;
    }

    private static RunProperties? PropertiesOf(InlineItem item)
    {
        return item switch
        {
            Run run => run.Properties,
            TextField field => field.Properties,
            LineBreak line => line.Properties,
            _ => null,
        };
    }

    private static string Describe(RunProperties? properties)
    {
        return properties is null ? "" : properties.Size + " " + properties.Bold + " " + properties.Italic + " " + properties.Language;
    }

    private static string Master()
    {
        using Presentation deck = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        return ElementRef.Of(deck.Masters[0]).ToString();
    }

    private static uint Id()
    {
        using Presentation deck = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        return deck.Slides[0].Id;
    }
}
