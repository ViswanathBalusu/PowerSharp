// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Conformance.Pdf;
using PowerSharp.Conformance.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// Every part of the Strict form of every deck is valid against the Strict schemas (spec 21 FR-PPTX-183, spec 36 FR-TST-194): the decks of the corpus, and decks built through the API.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("FR-PPTX-183")]
[Requirement("FR-TST-194")]
public sealed partial class StrictSchemaTests
{
    private static readonly Dictionary<string, Func<byte[]>> s_built = new(StringComparer.Ordinal)
    {
        ["built/text"] = TextRoundTripTests.BuildDeck,
        ["built/inheritance"] = InheritanceMatrixDeck.Build,
        ["built/rich"] = static () =>
        {
            using Presentation deck = PdfUaTests.RichDeck();
            return Save(deck, OoxmlConformance.Transitional);
        },
    };

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<string> Files()
    {
        return [.. s_built.Keys, .. CorpusApi.Query("format:pptx and not hostile and not malformed").Select(static file => file.Id)];
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void StrictForm_IsValid(string id)
    {
        SchemaSets sets = SchemaAssert.RequireSchemas();
        bool isBuilt = s_built.TryGetValue(id, out Func<byte[]>? build);
        byte[] input = isBuilt ? build!() : Read(id);

        // What is wrong in the input stays wrong in the output: PowerSharp keeps what it does not change (FR-TST-194). Nothing excuses an error in a deck that is built here.
        HashSet<(string, string, string)> known = isBuilt ? [] : [.. new SchemaValidator(sets).Validate(new MemoryStream(input)).Findings.Select(Key)];
        byte[] written;
        try
        {
            using var presentation = Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx });
            written = Save(presentation, OoxmlConformance.Strict);
        }
        catch (NotSupportedException exception)
        {
            Assert.Inconclusive($"{id} cannot be saved as Strict: {exception.Message}");
            return;
        }

        SchemaValidationResult result = new SchemaValidator(sets).Validate(new MemoryStream(written));

        Assert.AreEqual(ConformanceClass.Strict, result.Conformance);
        TestContext.WriteLine($"{id}: {result.Findings.Count(finding => known.Contains(Key(finding)))} errors come from the input.");
        string[] errors = [.. result.Findings.Where(finding => !known.Contains(Key(finding))).Select(static finding => finding.ToString())];
        Assert.IsEmpty(errors, $"{id}: {errors.Length} schema errors that the input does not have:\n{string.Join('\n', errors.Take(15))}");
    }

    private static (string Part, string Path, string Message) Key(SchemaFinding finding)
    {
        return (finding.Part, finding.Path, NamespacePattern().Replace(finding.Message, "ns"));
    }

    [GeneratedRegex("http://[^' ]*", RegexOptions.CultureInvariant)]
    private static partial Regex NamespacePattern();

    private static byte[] Read(string id)
    {
        PowerSharp.Testing.Corpus.CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in corpus/.cache; run: " + CorpusApi.FetchCommand);
        }

        return file.ReadAllBytes();
    }

    private static byte[] Save(Presentation presentation, OoxmlConformance conformance)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = conformance, ForceRewrite = true } });
        return output.ToArray();
    }
}
