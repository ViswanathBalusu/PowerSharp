// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Packaging;

/// <summary>
/// The Strict files of the corpus against their Transitional originals (T06.08.04, TR-PKG-010). PowerPoint saved both forms from one open presentation
/// (<c>corpus/fixtures/conformance/New-ConformancePairs.ps1</c>). The package layer gives both the same model: the parts with their content types, the relationships, and the
/// content of every part with its namespaces read through <see cref="NamespaceNormalizingReader"/>. The loaded presentations are compared by
/// <see cref="Pptx.ConformanceReadTests"/>, and what PowerSharp writes as Strict by <see cref="Pptx.StrictSchemaTests"/> for the whole corpus.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PKG-010")]
public sealed class StrictComparisonTests
{
    private const string PairTag = "conformance-pair:";
    private const string FormTag = "conformance-form:";

    // The two saves happened at different times, and the application counts the time of editing.
    private static readonly string[] s_volatile = ["/docProps/core.xml", "/docProps/app.xml"];

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void PackageModel_OfAStrictFile_IsThatOfItsTransitionalOriginal()
    {
        foreach ((string deck, byte[] transitional, byte[] strict) in Pairs())
        {
            SortedDictionary<string, string> expected = Model(transitional, ConformanceClass.Transitional, deck);
            SortedDictionary<string, string> actual = Model(strict, ConformanceClass.Strict, deck);

            CollectionAssert.AreEqual(expected.Keys, actual.Keys, deck);
            foreach ((string part, string content) in expected)
            {
                Assert.AreEqual(content, actual[part], deck + " " + part);
            }
        }
    }

    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void StrictOutput_OfEveryOriginal_IsValid_AndHasTheModelOfTheOriginal()
    {
        SchemaSets sets = SchemaAssert.RequireSchemas();
        foreach ((string deck, byte[] transitional, _) in Pairs())
        {
            using var presentation = Presentation.Load(transitional, new LoadOptions { Format = DocumentFormat.Pptx });
            using var output = new MemoryStream();
            presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } });
            byte[] written = output.ToArray();

            SchemaValidationResult result = new SchemaValidator(sets).Validate(new MemoryStream(written));
            Assert.AreEqual(ConformanceClass.Strict, result.Conformance, deck);
            Assert.IsTrue(result.IsValid, deck + ": " + string.Join('\n', result.Findings.Take(10)));

            SortedDictionary<string, string> expected = Model(transitional, ConformanceClass.Transitional, deck);
            SortedDictionary<string, string> actual = Model(written, ConformanceClass.Strict, deck);
            CollectionAssert.AreEqual(expected.Keys, actual.Keys, deck);
            foreach ((string part, string content) in expected)
            {
                Assert.AreEqual(content, actual[part], deck + " " + part);
            }
        }
    }

    private static List<(string Deck, byte[] Transitional, byte[] Strict)> Pairs()
    {
        var pairs = new List<(string, byte[], byte[])>();
        foreach (IGrouping<string, CorpusFile> pair in CorpusApi.Query("format:pptx and not malformed")
            .Where(static file => file.IsCached && Tag(file, PairTag) is not null)
            .GroupBy(static file => Tag(file, PairTag)!)
            .OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            var forms = pair.ToDictionary(static file => Tag(file, FormTag)!);
            if (forms.TryGetValue("transitional", out CorpusFile? transitional) && forms.TryGetValue("strict", out CorpusFile? strict))
            {
                pairs.Add((pair.Key, transitional.ReadAllBytes(), strict.ReadAllBytes()));
            }
        }

        if (pairs.Count == 0)
        {
            Assert.Inconclusive("The cache has no pair of the corpus with the tag " + PairTag + "<deck>. Fill it with: " + CorpusApi.FetchCommand);
        }

        return pairs;
    }

    private static string? Tag(CorpusFile file, string prefix)
    {
        return file.ManualTags.FirstOrDefault(tag => tag.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];
    }

    // One text for the package and one for each part.
    private static SortedDictionary<string, string> Model(byte[] input, ConformanceClass conformance, string deck)
    {
        using var scope = new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var package = OpcPackage.Open(new MemoryStream(input, writable: false), PackageReadOptions.Default, scope);
        Assert.AreEqual(conformance, package.Conformance, deck);
        var model = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["/"] = Describe(package.Relationships) };
        foreach (OpcPart part in package.Parts)
        {
            StringBuilder text = new StringBuilder(part.ContentType).Append('\n').Append(Describe(part.Relationships));
            if (!s_volatile.Contains(part.Name.Value, StringComparer.Ordinal))
            {
                using Stream stream = part.OpenRead();
                if (part.ContentType.EndsWith("xml", StringComparison.Ordinal))
                {
                    using var reader = new NamespaceNormalizingReader(XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }));
                    _ = text.Append(Normalize(XElement.Load(reader)));
                }
                else
                {
                    _ = text.Append(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)));
                }
            }

            model.Add(part.Name.Value, text.ToString());
        }

        return model;
    }

    private static string Describe(RelationshipCollection relationships)
    {
        return string.Concat(relationships
            .OrderBy(static relationship => relationship.Id, StringComparer.Ordinal)
            .Select(static relationship => $"{relationship.Id} {OoxmlNamespaces.ToTransitionalRelationshipType(relationship.Type)} {relationship.TargetMode} {relationship.Target}\n"));
    }

    // Prefixes, the order of attributes and the conformance attribute say nothing about the content. A percentage of Strict is a number with a sign, one of Transitional is in thousandths, and the kind of a graphic
    // is a namespace.
    private static XElement Normalize(XElement element)
    {
        return new XElement(
            element.Name,
            element.Attributes()
                .Where(static attribute => !attribute.IsNamespaceDeclaration && attribute.Name != "conformance")
                .OrderBy(static attribute => attribute.Name.ToString(), StringComparer.Ordinal)
                .Select(static attribute => new XAttribute(attribute.Name, Value(attribute.Value))),
            element.Nodes().Select(static node => node is XElement child ? Normalize(child) : node));
    }

    private static string Value(string value)
    {
        // The kinds of graphic data: table, chart, diagram.
        const string StrictGraphic = "http://purl.oclc.org/ooxml/drawingml/";
        if (value.StartsWith(StrictGraphic, StringComparison.Ordinal))
        {
            return "http://schemas.openxmlformats.org/drawingml/2006/" + value[StrictGraphic.Length..];
        }

        return value.EndsWith('%') && decimal.TryParse(value[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out decimal percent)
            ? (percent * 1000).ToString("0", CultureInfo.InvariantCulture)
            : value;
    }
}
