// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Tests.Slides;

/// <summary>
/// <c>resizeSlides</c> on a generated deck with a slide of texts, a table, groups, a picture and connectors (T40.17.04): the <see cref="DetailLevel.Layout"/> view after each mode and
/// size against a golden file, and the saved file against the round-trip harness and the schemas. The mode <c>reflow</c> has no fixture until it is supported (T40.18.04).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-120")]
public sealed class ResizeFixtureTests
{
    private const string Picture = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    // Sizes are in inches of the slide of 13.333 x 7.5; the connectors are glued, and one group is in another and rotated.
    private const string Slides = """
        { "ops": [
          { "op": "addSlide", "layout": { "hint": "bullets" }, "placeholders": { "title": "Texts", "body": "One\nTwo" }, "as": "texts" },
          { "op": "addShape", "parent": "$texts", "kind": "textBox", "bounds": { "x": "1in", "y": "6in", "width": "4in", "height": "0.5in" }, "text": "A box with 20 points", "as": "box" },
          { "op": "formatText", "target": "$box/text", "format": { "size": 20 } },
          { "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Table" }, "as": "table" },
          { "op": "addTable", "parent": "$table", "bounds": { "x": "2in", "y": "2in", "width": "8in" }, "headers": [ "Region", "Sales" ], "data": [ [ "North", "12" ], [ "South", "9" ] ] },
          { "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Groups" }, "as": "groups" },
          { "op": "addShape", "parent": "$groups", "kind": "autoShape", "preset": "rect", "bounds": { "x": "1in", "y": "2in", "width": "2in", "height": "1in" }, "text": "A", "as": "a" },
          { "op": "addShape", "parent": "$groups", "kind": "autoShape", "preset": "ellipse", "bounds": { "x": "4in", "y": "2in", "width": "2in", "height": "2in" }, "text": "B", "as": "b" },
          { "op": "addShape", "parent": "$groups", "kind": "autoShape", "preset": "rect", "bounds": { "x": "8in", "y": "4in", "width": "3in", "height": "1in" }, "text": "C", "as": "c" },
          { "op": "group", "targets": [ "$a", "$b" ], "as": "inner" },
          { "op": "setRotation", "target": "$inner", "degrees": 30 },
          { "op": "group", "targets": [ "$inner", "$c" ] },
          { "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Picture" }, "as": "picture" },
          { "op": "addPicture", "target": "$picture", "source": { "dataUri": "PICTURE" }, "bounds": { "x": "3in", "y": "2in", "width": "4in", "height": "4in" }, "altText": "A square" },
          { "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Connectors" }, "as": "connectors" },
          { "op": "addShape", "parent": "$connectors", "kind": "autoShape", "preset": "rect", "bounds": { "x": "1in", "y": "2in", "width": "2in", "height": "1in" }, "text": "From", "as": "from" },
          { "op": "addShape", "parent": "$connectors", "kind": "autoShape", "preset": "rect", "bounds": { "x": "8in", "y": "5in", "width": "2in", "height": "1in" }, "text": "To", "as": "to" },
          { "op": "addShape", "parent": "$connectors", "kind": "connector", "routing": "elbow", "start": { "shape": "$from", "site": 3 }, "end": { "shape": "$to", "site": 1 } },
          { "op": "addShape", "parent": "$connectors", "kind": "line", "from": { "x": "1in", "y": "6.5in" }, "to": { "x": "6in", "y": "4in" } }
        ] }
        """;

    // One value for each line, so that a golden file that changes has a readable difference.
    private static readonly JsonSerializerOptions s_indented = new() { WriteIndented = true, NewLine = "\n" };

    private static readonly OperationEngine s_engine = new(OperationRegistry.Core);

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("scale", "screen4x3")]
    [DataRow("fit", "screen4x3")]
    [DataRow("stretch", "screen4x3")]
    [DataRow("scale", "portrait")]
    [DataRow("fit", "portrait")]
    [DataRow("stretch", "portrait")]
    public void EachMode_GivesTheGoldenLayout_AndAFileThatRoundTrips(string mode, string size)
    {
        using Presentation deck = Resized(mode, size);

        string view = View(deck);
        Snapshot.Match(view, mode + "." + size);

        byte[] file = Save(deck);
        using var loaded = Presentation.Load(new MemoryStream(file, writable: false));
        Assert.AreEqual(view, View(loaded), "The view after loading.");
        PackageComparison comparison = PackageComparer.Compare(file, Save(loaded));
        Assert.IsEmpty(comparison.Failures, string.Join('\n', comparison.Failures));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("scale")]
    [DataRow("fit")]
    [DataRow("stretch")]
    public void EachMode_WritesAFileThatIsValid(string mode)
    {
        _ = SchemaAssert.RequireSchemas();
        using Presentation deck = Resized(mode, "screen4x3");

        SchemaAssert.Valid(Save(deck));
    }

    private static Presentation Resized(string mode, string size)
    {
        var deck = Presentation.Create(new CreateOptions { TimeProvider = new TestClock(SlideEditDeck.Now), IdSeed = new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]) });
        Apply(deck, Slides.Replace("PICTURE", Picture, StringComparison.Ordinal));
        string sides = size == "portrait" ? """{ "width": "7.5in", "height": "10in" }""" : "\"" + size + "\"";
        Apply(deck, "{ \"ops\": [ { \"op\": \"resizeSlides\", \"size\": " + sides + ", \"mode\": \"" + mode + "\" } ] }");
        return deck;
    }

    private static void Apply(Presentation deck, string request)
    {
        ApplyResult result = s_engine.ApplyJson(deck, request);
        Assert.IsTrue(result.Succeeded, string.Join('\n', result.Errors));
    }

    // Without the version and the etag, which count the changes of the model and not what it holds.
    private static string View(Presentation deck)
    {
        JsonObject view = JsonNode.Parse(deck.Describe(new DescribeOptions(DetailLevel.Layout, IncludeHidden: true)).ToJson())!.AsObject();
        _ = view.Remove("version");
        _ = view.Remove("etag");
        return view.ToJsonString(s_indented);
    }

    private static byte[] Save(Presentation deck)
    {
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }
}
