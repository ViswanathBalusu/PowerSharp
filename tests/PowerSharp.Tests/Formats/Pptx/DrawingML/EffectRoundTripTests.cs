// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.DrawingML.RoundTrip;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML;

/// <summary>
/// The effects round trip of T10.03.08 (TR-FMT-001) over the generated fixtures of <see cref="EffectFixtureCatalog"/>, driven through the real internal readers and writers:
/// <see cref="EffectListReader"/> and <see cref="EffectListWriter"/>, <see cref="EffectDagMapping"/>, and <see cref="BlipReader"/> and <see cref="BlipWriter"/> with the image
/// effects of <see cref="BlipEffectMapping"/> and the image layer of <see cref="ImageLayerMapping"/>. Each fixture is read, written, compared with the input by
/// <see cref="EffectSemanticComparer"/>, read again and written again; the second output must equal the first byte for byte (FR-TST-093) and the second read must give the model of
/// the first. The end-to-end test of the same fixtures, through <c>Presentation.Load</c> and <c>Save</c>, is in <c>tests/PowerSharp.Conformance</c> and cannot run until the
/// loader exists, because no assembly grants <c>InternalsVisibleTo</c> to that project (FR-TST-010).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-FMT-001")]
[Requirement("SR-FMT-060")]
[Requirement("SR-FMT-070")]
[Requirement("SR-FMT-080")]
[Requirement("FR-FMT-054")]
public sealed class EffectRoundTripTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string HdPhotoType = "http://schemas.microsoft.com/office/2007/relationships/hdphoto";

    private static readonly ImageReference s_png = new(BlobId.Compute(Encoding.UTF8.GetBytes("png bytes")), "image/png", EffectFixtureCatalog.PngPart);
    private static readonly ImageReference s_hdPhoto = new(BlobId.Compute(Encoding.UTF8.GetBytes("hd photo bytes")), "image/vnd.ms-photo", EffectFixtureCatalog.HdPhotoPart);

    // What one pass of read and write gives.
    private sealed record Pass(object? Model, string Written, RelationshipCollection WrittenRelationships, List<string> Problems);

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static RelationshipCollection ReadRelationships()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, EffectFixtureCatalog.PngId);
        _ = relationships.Add(HdPhotoType, "../media/hdphoto1.wdp", TargetMode.Internal, EffectFixtureCatalog.HdPhotoId);
        _ = relationships.Add(ImageType, EffectFixtureCatalog.LinkTarget, TargetMode.External, EffectFixtureCatalog.LinkId);
        return relationships;
    }

    private static RelationshipBlipHost ReadHost(RelationshipCollection relationships)
    {
        return new RelationshipBlipHost(
            relationships,
            static part => string.Equals(part.Value, s_png.PartName, StringComparison.Ordinal) ? s_png : string.Equals(part.Value, s_hdPhoto.PartName, StringComparison.Ordinal) ? s_hdPhoto : null);
    }

    private static RelationshipBlipWriteHost WriteHost(RelationshipCollection relationships)
    {
        return new RelationshipBlipWriteHost(relationships, static image => image.PartName is { } name ? PartName.Parse(name) : null);
    }

    private static Func<string, string> Keys(RelationshipCollection relationships)
    {
        return id =>
        {
            Relationship? relationship = relationships.GetById(id);
            return relationship is null
                ? "(no relationship " + id + ")"
                : EffectFixturePackage.RelationshipKey(relationship.Type, relationship.TargetMode == TargetMode.External, relationship.Target);
        };
    }

    private static string ElementName(EffectFixtureKind kind)
    {
        return kind switch
        {
            EffectFixtureKind.EffectList => "effectLst",
            EffectFixtureKind.EffectDag => "effectDag",
            _ => "blipFill",
        };
    }

    // Reads the fixture element of <p:root ...>XML</p:root>: the model, and what the writer needs of what the reader kept beside it.
    private static (object Model, object? Details, Action<PptxXmlWriter, NamespaceOrder, RelationshipBlipWriteHost> Write, Action<NamespaceOrder> Register) Read(
        EffectFixtureKind kind,
        string xml,
        RelationshipCollection relationships,
        RecordingDiagnosticsSink sink)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        string document = "<p:root " + EffectFixtureCatalog.NamespaceDeclarations + ">" + xml + "</p:root>";
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(document)), SlidePart, ownsStream: true);
        string name = ElementName(kind);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || !string.Equals(reader.LocalName, name, StringComparison.Ordinal))
            {
                continue;
            }

            RelationshipBlipHost host = ReadHost(relationships);
            switch (kind)
            {
                case EffectFixtureKind.EffectList:
                    {
                        EffectListReadResult list = EffectListReader.Read(context, reader, host);
                        return (
                            list.List,
                            list.Details,
                            (writer, _, writeHost) => Assert.IsTrue(EffectListWriter.Write(writer, list.List, writeHost, list.Details)),
                            namespaces => EffectListWriter.RegisterNamespaces(namespaces, list.List, list.Details));
                    }

                case EffectFixtureKind.EffectDag:
                    {
                        EffectDag dag = EffectDagMapping.Read(context, reader, host);
                        return (
                            dag.Root,
                            null,
                            (writer, _, writeHost) => Assert.IsTrue(EffectDagMapping.Write(writer, dag, writeHost)),
                            namespaces => EffectDagMapping.RegisterNamespaces(namespaces, dag.Root));
                    }

                default:
                    {
                        FillReadResult result = BlipReader.ReadBlipFill(context, reader, host);
                        var fill = (PictureFill)result.Fill!;
                        return (
                            fill,
                            result.Details,
                            (writer, _, writeHost) => BlipWriter.WriteBlipFill(writer, fill, writeHost, result.Details),
                            namespaces => BlipWriter.RegisterNamespaces(namespaces, fill, result.Details));
                    }
            }
        }

        Assert.Fail("The fixture has no " + name + ".");
        return default;
    }

    // One pass: read the XML (under the relationships that its identifiers name), write what was read into a part of its own, and note what went wrong.
    private static Pass ReadAndWrite(EffectFixtureKind kind, string xml, RelationshipCollection readRelationships)
    {
        var problems = new List<string>();
        var readSink = new RecordingDiagnosticsSink();
        (object model, _, Action<PptxXmlWriter, NamespaceOrder, RelationshipBlipWriteHost> write, Action<NamespaceOrder> register) = Read(kind, xml, readRelationships, readSink);
        foreach (Diagnostic diagnostic in readSink.Diagnostics)
        {
            problems.Add("the read reported " + diagnostic.Code.Value);
        }

        var writtenRelationships = new RelationshipCollection(PartName.Parse(SlidePart));
        var writeSink = new RecordingDiagnosticsSink();
        string written;
        using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(writeSink)))
        using (var stream = new MemoryStream())
        {
            using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
            {
                var namespaces = new NamespaceOrder("p", EffectFixtureCatalog.P);
                _ = namespaces.UseKnown("a");
                _ = namespaces.UseKnown("r");
                register(namespaces);
                writer.StartRoot("root", namespaces);
                write(writer, namespaces, WriteHost(writtenRelationships));
                writer.EndElement();
                writer.Complete();
            }

            string text = Encoding.UTF8.GetString(stream.ToArray());
            int open = text.IndexOf('>', text.IndexOf("<p:root", StringComparison.Ordinal));
            int close = text.LastIndexOf("</p:root>", StringComparison.Ordinal);
            written = text.Substring(open + 1, close - open - 1);
        }

        foreach (Diagnostic diagnostic in writeSink.Diagnostics)
        {
            problems.Add("the write reported " + diagnostic.Code.Value);
        }

        return new Pass(model, written, writtenRelationships, problems);
    }

    // Runs the whole round trip of a fixture and gives what is wrong with it, empty when nothing is.
    private static List<string> RoundTrip(EffectFixture fixture)
    {
        Pass first = ReadAndWrite(fixture.Kind, fixture.Xml, ReadRelationships());
        List<string> problems = first.Problems;

        // The read and the write lose nothing the semantic comparison can see.
        IReadOnlyList<string> differences = EffectSemanticComparer.Compare(fixture.Xml, first.Written, Keys(ReadRelationships()), Keys(first.WrittenRelationships));
        foreach (string difference in differences)
        {
            problems.Add("input and output differ at " + difference);
        }

        // The output is a fixed point: reading it gives the model of the input, and writing that gives the output again.
        Pass second = ReadAndWrite(fixture.Kind, first.Written, first.WrittenRelationships);
        problems.AddRange(second.Problems.Select(static p => "second pass: " + p));
        if (!ModelsEqual(first.Model, second.Model))
        {
            problems.Add("the model read from the output is not the model read from the input");
        }

        if (!string.Equals(first.Written, second.Written, StringComparison.Ordinal))
        {
            problems.Add("the second output differs from the first:\n  first:  " + first.Written + "\n  second: " + second.Written);
        }

        return problems;
    }

    private static bool ModelsEqual(object? first, object? second)
    {
        return Equals(first, second);
    }

    private static void AssertNoProblems(IEnumerable<EffectFixture> fixtures)
    {
        var report = new List<string>();
        int count = 0;
        foreach (EffectFixture fixture in fixtures)
        {
            count++;
            List<string> problems;
            try
            {
                problems = RoundTrip(fixture);
            }
            catch (Exception exception) when (exception is not AssertFailedException)
            {
                problems = ["threw " + exception.GetType().Name + ": " + exception.Message];
            }

            foreach (string problem in problems)
            {
                report.Add(fixture.Id + ": " + problem + "\n  input: " + fixture.Xml);
            }
        }

        Assert.IsGreaterThan(0, count, "There are no fixtures.");
        Assert.IsEmpty(report, count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " fixtures, " + report.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " problems:\n" + string.Join("\n", report.Take(20)));
    }

    // ---- the catalog ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Catalog_HasUniqueIdentifiersAndWellFormedXml()
    {
        string[] duplicates = [.. EffectFixtureCatalog.All.GroupBy(static f => f.Id, StringComparer.Ordinal).Where(static g => g.Count() > 1).Select(static g => g.Key)];
        Assert.IsEmpty(duplicates, "Duplicate fixture identifiers: " + string.Join(", ", duplicates));

        foreach (EffectFixture fixture in EffectFixtureCatalog.All)
        {
            XElement wrapper = EffectSemanticComparer.Parse(fixture.Xml);
            string expected = ElementName(fixture.Kind);
            Assert.AreEqual(1, wrapper.Elements().Count(), fixture.Id);
            Assert.AreEqual(expected, wrapper.Elements().Single().Name.LocalName, fixture.Id);
        }

        Assert.IsGreaterThan(500, EffectFixtureCatalog.All.Count);
    }

    [TestMethod]
    public void Catalog_CoversEveryEffectAndEveryDagElement()
    {
        string[] lists = [.. EffectFixtureCatalog.OfKind(EffectFixtureKind.EffectList).Select(static f => f.Xml)];
        foreach (string effect in new[] { "blur", "fillOverlay", "glow", "innerShdw", "outerShdw", "prstShdw", "reflection", "softEdge" })
        {
            Assert.IsTrue(lists.Any(x => x.Contains("<a:" + effect, StringComparison.Ordinal)), "No list fixture has a:" + effect);
        }

        foreach (string preset in EffectFixtureCatalog.PresetShadows)
        {
            Assert.IsTrue(lists.Any(x => x.Contains("prst=\"" + preset + "\"", StringComparison.Ordinal)), "No list fixture has the preset " + preset);
        }

        string[] dags = [.. EffectFixtureCatalog.OfKind(EffectFixtureKind.EffectDag).Select(static f => f.Xml)];
        Assert.AreEqual(30, EffectFixtureCatalog.DagElementNames.Length);
        foreach (string element in EffectFixtureCatalog.DagElementNames)
        {
            Assert.IsTrue(dags.Any(x => x.Contains("<a:" + element + ">", StringComparison.Ordinal) || x.Contains("<a:" + element + " ", StringComparison.Ordinal) || x.Contains("<a:" + element + "/>", StringComparison.Ordinal)), "No DAG fixture has a:" + element);
        }

        string[] blips = [.. EffectFixtureCatalog.OfKind(EffectFixtureKind.BlipFill).Where(static f => f.Id.StartsWith("blip/", StringComparison.Ordinal)).Select(static f => f.Xml)];
        Assert.AreEqual(17, EffectFixtureCatalog.BlipEffectNames.Length);
        foreach (string effect in EffectFixtureCatalog.BlipEffectNames)
        {
            Assert.IsTrue(blips.Any(x => x.Contains("<a:" + effect, StringComparison.Ordinal)), "No blip fixture has a:" + effect);
        }

        string[] layers = [.. EffectFixtureCatalog.OfKind(EffectFixtureKind.BlipFill).Where(static f => f.Id.StartsWith("layer/", StringComparison.Ordinal)).Select(static f => f.Xml)];
        Assert.AreEqual(27, EffectFixtureCatalog.ImageLayerEffects.Length);
        foreach ((string name, _, _) in EffectFixtureCatalog.ImageLayerEffects)
        {
            Assert.IsTrue(layers.Any(x => x.Contains("<a14:" + name, StringComparison.Ordinal)), "No layer fixture has a14:" + name);
        }
    }

    [TestMethod]
    public void Catalog_HasEveryColourKindAndTransformInsideEveryColouredEffect()
    {
        Assert.AreEqual(28, EffectFixtureCatalog.ColorTransforms.Length);
        string[] lists = [.. EffectFixtureCatalog.OfKind(EffectFixtureKind.EffectList).Select(static f => f.Id)];
        foreach (string effect in EffectFixtureCatalog.ColoredEffects)
        {
            foreach ((string kind, _) in EffectFixtureCatalog.ColorKinds)
            {
                CollectionAssert.Contains(lists, "list/color/" + effect + "/" + kind);
            }
        }

        foreach ((string name, _) in EffectFixtureCatalog.ColorTransforms)
        {
            CollectionAssert.Contains(lists, "list/transform/" + name);
        }
    }

    [TestMethod]
    public void Catalog_DeclaresEveryDefaultedAttributeAtItsDefaultAndAwayFromIt()
    {
        string[] xml = [.. EffectFixtureCatalog.All.Select(static f => f.Xml)];
        var elements = xml.SelectMany(x => EffectSemanticComparer.Parse(x).Descendants()).Where(static e => e.Name.Namespace == EffectFixtureCatalog.A).ToList();
        foreach ((string key, string schemaDefault) in EffectSemanticComparer.Defaults)
        {
            string[] parts = key.Split('@');
            string[] values = [.. elements.Where(e => e.Name.LocalName == parts[0]).Select(e => (string?)e.Attribute(parts[1])).Where(static v => v is not null).Select(static v => v == "true" ? "1" : v == "false" ? "0" : v!)];
            Assert.IsTrue(values.Contains(schemaDefault), key + " is never declared at its default " + schemaDefault);
            Assert.IsTrue(values.Any(v => v != schemaDefault), key + " is never declared away from its default");
        }
    }

    [TestMethod]
    public void Comparer_HasTheDefaultsOfTheSchemaAndNoOther()
    {
        foreach ((string key, string schemaDefault) in EffectSemanticComparer.Defaults)
        {
            string[] parts = key.Split('@');
            string Element(string? value)
            {
                return "<a:" + parts[0] + (value is null ? string.Empty : " " + parts[1] + "=\"" + value + "\"") + "/>";
            }

            Assert.IsEmpty(EffectSemanticComparer.Compare(Element(null), Element(schemaDefault)), key);
            string other = schemaDefault switch { "1" => "0", "0" => "1", "b" => "t", "sib" => "tree", _ => "77" };
            Assert.IsNotEmpty(EffectSemanticComparer.Compare(Element(null), Element(other)), key);
        }
    }

    // ---- the comparison itself --------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Comparer_AcceptsOnlyTheNormalizationsOfTheRules()
    {
        // NR-36-01: prefixes; NR-36-02: attribute order; NR-36-03: a default declared on one side only; NR-36-04: booleans and hexadecimal case; NR-36-08, 09: whitespace and comments.
        const string Expected = "<a:effectLst><a:outerShdw dist=\"5\" rotWithShape=\"0\" algn=\"b\"><a:srgbClr val=\"ff00aa\"/></a:outerShdw></a:effectLst>";
        const string Actual = "<q:effectLst xmlns:q=\"" + EffectFixtureCatalog.A + "\">\n  <!-- c -->\n  <q:outerShdw rotWithShape=\"false\" dist=\"5\" sx=\"100000\"><q:srgbClr val=\"FF00AA\"/></q:outerShdw>\n</q:effectLst>";
        Assert.IsEmpty(EffectSemanticComparer.Compare(Expected, Actual));
    }

    [TestMethod]
    public void Comparer_ReportsEachOtherDifferenceWithItsPath()
    {
        const string Expected = "<a:effectLst><a:glow rad=\"5\"><a:srgbClr val=\"FF0000\"/></a:glow><a:softEdge rad=\"1\"/></a:effectLst>";

        IReadOnlyList<string> value = EffectSemanticComparer.Compare(Expected, Expected.Replace("rad=\"5\"", "rad=\"6\"", StringComparison.Ordinal));
        Assert.AreEqual(1, value.Count);
        StringAssert.StartsWith(value[0], "/w/a:effectLst/a:glow@rad: AttributeValue, expected \"5\", actual \"6\"");

        IReadOnlyList<string> color = EffectSemanticComparer.Compare(Expected, Expected.Replace("FF0000", "FF0001", StringComparison.Ordinal));
        StringAssert.StartsWith(color.Single(), "/w/a:effectLst/a:glow/a:srgbClr@val");

        IReadOnlyList<string> order = EffectSemanticComparer.Compare(Expected, "<a:effectLst><a:softEdge rad=\"1\"/><a:glow rad=\"5\"><a:srgbClr val=\"FF0000\"/></a:glow></a:effectLst>");
        Assert.IsNotEmpty(order, "Child order is significant.");

        Assert.IsNotEmpty(EffectSemanticComparer.Compare(Expected, "<a:effectLst><a:glow rad=\"5\"><a:srgbClr val=\"FF0000\"/></a:glow></a:effectLst>"), "A missing element.");
        Assert.IsNotEmpty(EffectSemanticComparer.Compare("<a:blur/>", "<a:blur grow=\"0\"/>"), "A default away from the default.");
        Assert.IsNotEmpty(EffectSemanticComparer.Compare("<a:blur rad=\"10\"/>", "<a:blur rad=\"011\"/>"), "Another number.");
        Assert.IsEmpty(EffectSemanticComparer.Compare("<a:blur rad=\"10\"/>", "<a:blur rad=\"010\"/>"), "The same number (NR-36-04).");
        Assert.IsNotEmpty(EffectSemanticComparer.Compare("<a:blur/>", "<a:softEdge/>"), "Another element.");
    }

    [TestMethod]
    public void Comparer_MapsRelationshipIdentifiersThroughTheirTargets()
    {
        string Key(string id)
        {
            return id is "rId1" or "rId9" ? "image|internal|ppt/media/a.png" : "image|internal|ppt/media/b.png";
        }

        const string Expected = "<a:blip r:embed=\"rId1\"/>";
        Assert.IsEmpty(EffectSemanticComparer.Compare(Expected, "<a:blip r:embed=\"rId9\"/>", Key, Key));
        Assert.IsNotEmpty(EffectSemanticComparer.Compare(Expected, "<a:blip r:embed=\"rId2\"/>", Key, Key));
        Assert.IsNotEmpty(EffectSemanticComparer.Compare(Expected, "<a:blip r:embed=\"rId9\"/>"), "Without a mapping the identifiers are compared as written.");
    }

    // ---- the round trip ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void EffectLists_RoundTrip_WithNoSemanticDifference()
    {
        AssertNoProblems(EffectFixtureCatalog.OfKind(EffectFixtureKind.EffectList));
    }

    [TestMethod]
    public void EffectDags_RoundTrip_WithNoSemanticDifference()
    {
        AssertNoProblems(EffectFixtureCatalog.OfKind(EffectFixtureKind.EffectDag));
    }

    [TestMethod]
    public void ImageEffects_RoundTrip_WithNoSemanticDifference()
    {
        AssertNoProblems(EffectFixtureCatalog.OfKind(EffectFixtureKind.BlipFill).Where(static f => f.Id.StartsWith("blip/", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ImageLayers_RoundTrip_WithNoSemanticDifference()
    {
        AssertNoProblems(EffectFixtureCatalog.OfKind(EffectFixtureKind.BlipFill).Where(static f => f.Id.StartsWith("layer/", StringComparison.Ordinal)));
    }

}
