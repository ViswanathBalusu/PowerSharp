// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>What DeckView says about a presentation that was read from an OpenDocument file (T23.24.01, FR-ODP-500).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-500")]
public sealed class OdfDeckViewContributorTests
{
    private const string Foreign = " xmlns:loext=\"urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0\" xmlns:acme=\"urn:example:acme\"";

    private const string Rectangle = "<draw:rect draw:name=\"R\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"3cm\"";

    private static MemoryStream Flat(string shapes, string styles, string generator, string declarations)
    {
        return new MemoryStream(Encoding.UTF8.GetBytes(
            "<office:document xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\""
            + " xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\""
            + " xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" xmlns:meta=\"urn:oasis:names:tc:opendocument:xmlns:meta:1.0\"" + declarations
            + " office:version=\"1.3\" office:mimetype=\"application/vnd.oasis.opendocument.presentation\">" + generator
            + "<office:styles>" + styles + "</office:styles>"
            + "<office:automatic-styles><style:page-layout style:name=\"PM\"><style:page-layout-properties fo:page-width=\"28cm\" fo:page-height=\"21cm\"/></style:page-layout>"
            + "<style:style style:name=\"g\" style:family=\"graphic\"><style:graphic-properties draw:fill=\"hatch\" draw:fill-hatch-name=\"h\"/></style:style></office:automatic-styles>"
            + "<office:master-styles><style:master-page style:name=\"M\" style:page-layout-name=\"PM\"/></office:master-styles>"
            + "<office:body><office:presentation><draw:page draw:name=\"p\" draw:master-page-name=\"M\">" + shapes + "</draw:page></office:presentation></office:body></office:document>"));
    }

    private static JsonElement Deck(Presentation presentation, DetailLevel detail)
    {
        var root = JsonElement.Parse(presentation.Describe(new DescribeOptions(detail)).ToJson());
        return root.TryGetProperty("deck", out JsonElement deck) ? deck : root;
    }

    private static string? Find(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            return element.EnumerateArray().Select(item => Find(item, name)).FirstOrDefault(static found => found is not null);
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return element.TryGetProperty(name, out JsonElement value) ? value.GetRawText() : element.EnumerateObject().Select(property => Find(property.Value, name)).FirstOrDefault(static found => found is not null);
    }

    [TestMethod]
    public void Full_OfALibreOfficeFile_NamesWhatTheLoadApproximated()
    {
        using MemoryStream file = Flat(
            Rectangle + " draw:style-name=\"g\"/>",
            "<draw:hatch draw:name=\"h\" draw:style=\"double\" draw:color=\"#ff0000\" draw:distance=\"0.1cm\" draw:rotation=\"450\"/>",
            "<office:meta><meta:generator>LibreOffice/24.8.1.2$Linux_X86_64 LibreOffice_project/87fa9aec</meta:generator></office:meta>",
            Foreign);
        using var presentation = Presentation.Load(file);
        string reference = ElementRef.Of(presentation.Slides[0].Shapes.Shapes.Single(static shape => shape.Name == "R")).ToString();

        JsonElement deck = Deck(presentation, DetailLevel.Full);

        Assert.AreEqual("\"fodp\"", Find(deck, "sourceFormat"));
        Assert.AreEqual("[\"fill.hatch\"]", Find(deck, "legacy"));
        using var odf = JsonDocument.Parse(Find(deck, "odf")!);
        Assert.AreEqual("1.3", odf.RootElement.GetProperty("version").GetString());
        Assert.AreEqual("LibreOffice/24.8.1.2$Linux_X86_64 LibreOffice_project/87fa9aec", odf.RootElement.GetProperty("generator").GetString());
        Assert.AreEqual("loext urn:example:acme", string.Join(' ', odf.RootElement.GetProperty("extensions").EnumerateArray().Select(static name => name.GetString())));
        Assert.IsFalse(odf.RootElement.GetProperty("roundTripMarkers").GetBoolean());
        JsonElement loss = odf.RootElement.GetProperty("loadReport").EnumerateArray().Single(static loss => loss.GetProperty("code").GetString() == "PS2315");
        Assert.AreEqual("fill.hatch", loss.GetProperty("feature").GetString());
        Assert.AreEqual("minor", loss.GetProperty("severity").GetString());
        Assert.AreEqual(1, loss.GetProperty("count").GetInt32());
        Assert.AreEqual(reference, loss.GetProperty("ref").GetString());
    }

    [TestMethod]
    public void Full_OfAFileOfPowerSharp_HasTheMarkersAndNoLegacy()
    {
        using var made = Presentation.Create();
        _ = made.Slides.Add(made.Masters[0].Layouts[0]);
        using var stream = new MemoryStream();
        made.Save(stream, DocumentFormat.Otp);
        stream.Position = 0;
        using var presentation = Presentation.Load(stream);

        JsonElement deck = Deck(presentation, DetailLevel.Full);

        Assert.AreEqual("\"otp\"", Find(deck, "sourceFormat"));
        Assert.IsNull(Find(deck, "legacy"));
        using var odf = JsonDocument.Parse(Find(deck, "odf")!);
        Assert.IsTrue(odf.RootElement.GetProperty("roundTripMarkers").GetBoolean());
    }

    [TestMethod]
    public void Outline_HasTheFormatOnly()
    {
        using MemoryStream file = Flat(Rectangle + "/>", string.Empty, string.Empty, string.Empty);
        using var presentation = Presentation.Load(file);
        using var created = Presentation.Create();

        JsonElement deck = Deck(presentation, DetailLevel.Outline);

        Assert.AreEqual("\"fodp\"", Find(deck, "sourceFormat"));
        Assert.IsNull(Find(deck, "odf"));
        Assert.IsNull(Find(Deck(created, DetailLevel.Full), "sourceFormat"));
        Assert.IsNull(Find(Deck(created, DetailLevel.Full), "odf"));
    }
}
