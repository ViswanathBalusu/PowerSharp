// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>Tests that <see cref="PptxSaveOptions.Conformance"/> selects the class of the output (T21.07.01, FR-PPTX-182, SR-PPTX-004).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ConformanceSelectionTests
{
    private const string StrictPrefix = "http://purl.oclc.org/ooxml/";
    private const string TransitionalPrefix = "http://schemas.openxmlformats.org/";
    private const string Item = "<item xmlns=\"http://schemas.openxmlformats.org/drawingml/2006/main\" pos=\"50000\"/>";

    private static readonly string[] s_edited = ["docProps/app.xml", "ppt/slides/_rels/slide1.xml.rels", "ppt/slides/slide1.xml"];

    // Names under the Transitional prefix that every class shares.
    private static readonly string[] s_shared = ["package/2006/", "markup-compatibility/2006"];

    [TestMethod]
    [Requirement("FR-PPTX-182")]
    [DataRow(false, OoxmlConformance.AsLoaded, OoxmlConformance.Transitional)]
    [DataRow(false, OoxmlConformance.Transitional, OoxmlConformance.Transitional)]
    [DataRow(false, OoxmlConformance.Strict, OoxmlConformance.Strict)]
    [DataRow(false, OoxmlConformance.Ecma376First, OoxmlConformance.Transitional)]
    [DataRow(true, OoxmlConformance.AsLoaded, OoxmlConformance.Strict)]
    [DataRow(true, OoxmlConformance.Transitional, OoxmlConformance.Transitional)]
    [DataRow(true, OoxmlConformance.Strict, OoxmlConformance.Strict)]
    [DataRow(true, OoxmlConformance.Ecma376First, OoxmlConformance.Transitional)]
    public void Save_EditedDeck_IsInTheClassOfTheOption(bool isStrict, OoxmlConformance option, OoxmlConformance expected)
    {
        using Presentation presentation = Load(isStrict ? MinimalPptx.Strict() : MinimalPptx.Transitional());
        AddBox(presentation.Slides[0]);

        byte[] saved = Save(presentation, new PptxSaveOptions { Conformance = option });

        AssertClass(saved, expected == OoxmlConformance.Strict, isMainWritten: !isStrict);
        using Presentation again = Load(saved);
        Assert.AreEqual(expected, again.SourceConformance);
        Assert.HasCount(presentation.Slides[0].Shapes.Shapes.Count, again.Slides[0].Shapes.Shapes);
        Assert.AreEqual("Edited", ((AutoShape)again.Slides[0].Shapes.Shapes[^1]).TextBody!.Paragraphs.Single().Runs.Single().Text);
    }

    [TestMethod]
    [Requirement("FR-PPTX-182")]
    public void Save_NewDeck_IsTransitionalUnlessStrictIsAskedFor()
    {
        using var presentation = Presentation.Create();

        AssertClass(Save(presentation, new PptxSaveOptions()), isStrict: false);
        AssertClass(Save(presentation, new PptxSaveOptions { Conformance = OoxmlConformance.Strict }), isStrict: true);
    }

    [TestMethod]
    [Requirement("FR-PPTX-182")]
    public void Save_AnEditedStrictDeck_CopiesThePartsThatTheEditDidNotTouch()
    {
        byte[] source = MinimalPptx.Strict();
        using Presentation presentation = Load(source);
        AddBox(presentation.Slides[0]);

        Dictionary<string, string> before = ReadParts(source);
        Dictionary<string, string> after = ReadParts(Save(presentation, new PptxSaveOptions()));

        string[] changed = [.. after.Where(part => !before.TryGetValue(part.Key, out string? old) || old != part.Value).Select(static part => part.Key).Order(StringComparer.Ordinal)];
        CollectionAssert.IsSubsetOf(changed, s_edited);
        CollectionAssert.Contains(changed, "ppt/slides/slide1.xml");
    }

    [TestMethod]
    [Requirement("FR-PPTX-182")]
    public void Save_ThereAndBack_GivesTheSameParts()
    {
        byte[] first = Convert(new RepairDeck().Build().Build(), OoxmlConformance.Transitional, force: true);

        byte[] strict = Convert(first, OoxmlConformance.Strict);
        byte[] back = Convert(strict, OoxmlConformance.Transitional);

        AssertClass(strict, isStrict: true);
        Dictionary<string, string> expected = ReadParts(first);
        Dictionary<string, string> actual = ReadParts(back);
        CollectionAssert.AreEquivalent(expected.Keys, actual.Keys);
        foreach ((string name, string content) in expected)
        {
            // A declaration that an outer element makes already is not repeated, and a copied part keeps its own spelling of the prolog and of empty elements.
            Assert.AreEqual(WithoutDeclarations(content), WithoutDeclarations(actual[name]), name);
        }
    }

    [TestMethod]
    [Requirement("FR-PPTX-182")]
    public void Save_CustomXmlItem_IsCopiedInEveryClass()
    {
        OpcBuilder builder = new RepairDeck().Build();
        _ = builder.AddPart("/customXml/item1.xml", "application/xml", Encoding.UTF8.GetBytes(Item));
        _ = builder.Parts.Single(static part => part.PartName == RepairDeck.Main).AddRelationship(RepairDeck.R + "/customXml", "../customXml/item1.xml", id: "rId91");

        Assert.AreEqual(Item, ReadParts(Convert(builder.Build(), OoxmlConformance.Strict))["customXml/item1.xml"]);
    }

    [TestMethod]
    [Requirement("FR-PPTX-182")]
    public void Save_FlatXml_CanBeStrict()
    {
        using Presentation presentation = Load(MinimalPptx.Transitional());
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.PptxFlatXml, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } });
        output.Position = 0;

        using var again = Presentation.Load(output, new LoadOptions { Format = DocumentFormat.PptxFlatXml });
        Assert.AreEqual(OoxmlConformance.Strict, again.SourceConformance);
        Assert.HasCount(presentation.Slides.Count, again.Slides);
    }

    internal static byte[] Save(Presentation presentation, PptxSaveOptions options, IDiagnosticsSink? sink = null)
    {
        using var output = new MemoryStream();
        var save = new SaveOptions { Pptx = options };
        presentation.Save(output, DocumentFormat.Pptx, sink is null ? save : save with { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        return output.ToArray();
    }

    internal static Dictionary<string, string> ReadParts(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package));
        var parts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            parts.Add(entry.FullName, reader.ReadToEnd());
        }

        return parts;
    }

    // Every name of the Office vocabularies is in the spelling of the class.
    private static void AssertClass(byte[] package, bool isStrict, bool isMainWritten = true)
    {
        foreach ((string name, string content) in ReadParts(package).Where(static part => part.Key.EndsWith(".xml", StringComparison.Ordinal) || part.Key.EndsWith(".rels", StringComparison.Ordinal)))
        {
            foreach (Match match in Regex.Matches(content, "\"(http://(?:purl\\.oclc\\.org/ooxml|schemas\\.openxmlformats\\.org)/[^\"]*)\""))
            {
                string uri = match.Groups[1].Value;
                if (uri.StartsWith(StrictPrefix, StringComparison.Ordinal))
                {
                    Assert.IsTrue(isStrict, name + ": " + uri);
                }
                else if (!s_shared.Any(shared => uri.StartsWith(TransitionalPrefix + shared, StringComparison.Ordinal)))
                {
                    Assert.IsFalse(isStrict, name + ": " + uri);
                }
            }
        }

        // MinimalPptx has no conformance attribute, and an untouched part is copied.
        if (!isStrict || isMainWritten)
        {
            Assert.AreEqual(isStrict, ReadParts(package)["ppt/presentation.xml"].Contains("conformance=\"strict\"", StringComparison.Ordinal));
        }
    }

    private static string WithoutDeclarations(string xml)
    {
        return Regex.Replace(xml, "^<\\?xml[^>]*>\\s*| xmlns:\\w+=\"[^\"]*\"| (?=/>)", string.Empty);
    }

    private static byte[] Convert(byte[] package, OoxmlConformance conformance, bool force = false)
    {
        using Presentation presentation = Load(package);
        return Save(presentation, new PptxSaveOptions { Conformance = conformance, ForceRewrite = force });
    }

    private static void AddBox(SlideBase page)
    {
        var box = new AutoShape { Name = "Box", IsTextBox = true };
        page.Shapes.Shapes.Add(box);
        box.Transform = new DeclaredTransform(new Point2D(new Length(914_400), new Length(457_200)), new Size2D(new Length(1_828_800), new Length(685_800)), null, null, null);
        _ = box.EnsureTextBody().Paragraphs[0].AppendRun("Edited");
    }

    private static Presentation Load(byte[] package)
    {
        return Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
    }
}
