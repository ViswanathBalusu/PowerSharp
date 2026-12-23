// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Text;

/// <summary>
/// Schema validation of the parts with text that PowerSharp writes (T11.23.02, spec 11 TR-TXT-003): from every deck of the corpus that is valid itself, and from decks
/// built through the API, as Transitional and as Strict.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-TXT-003")]
[Requirement("FR-TST-194")]
public sealed partial class TextSchemaTests
{
    /// <summary>The decks: <c>built</c> and <c>matrix</c> are built in memory, the others come from the corpus.</summary>
    public static IEnumerable<string> Files()
    {
        return ["built", "matrix", .. CorpusApi.Query("format:pptx and not hostile and not malformed").Select(static file => file.Id)];
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void WrittenDeck_IsValidAsTransitionalAndStrict(string id)
    {
        SchemaSets sets = SchemaAssert.RequireSchemas();
        byte[] input = Input(id);

        // What is wrong in the input stays wrong in the output: PowerSharp keeps parts that it does not change (FR-TST-194).
        // The other conformance class has other namespaces in its messages. Nothing excuses an error in a deck that is built here.
        HashSet<(string Part, string Path, string Message)> known = id is "built" or "matrix" ? [] : [.. new SchemaValidator(sets).Validate(new MemoryStream(input)).Findings.Select(Key)];
        List<string> errors = [];
        foreach (OoxmlConformance conformance in (OoxmlConformance[])[OoxmlConformance.Transitional, OoxmlConformance.Strict])
        {
            byte[] written;
            try
            {
                written = Save(input, conformance);
            }
            catch (NotSupportedException exception)
            {
                Assert.Inconclusive($"{id} cannot be saved as {conformance}: {exception.Message}");
                return;
            }

            SchemaValidationResult result = new SchemaValidator(sets).Validate(new MemoryStream(written));
            Assert.AreEqual(conformance == OoxmlConformance.Strict ? ConformanceClass.Strict : ConformanceClass.Transitional, result.Conformance);
            errors.AddRange(result.Findings.Where(finding => IsText(finding) && !known.Contains(Key(finding))).Select(finding => $"{conformance} {finding}"));
        }

        Assert.IsEmpty(errors, $"{id}: {errors.Count} schema errors that the input does not have:\n{string.Join('\n', errors.Take(15))}");
    }

    private static (string Part, string Path, string Message) Key(SchemaFinding finding)
    {
        return (finding.Part, finding.Path, NamespacePattern().Replace(finding.Message, "ns"));
    }

    // Other chapters have schema tests of their own parts; this one looks at text bodies, text styles and the fields of the header and footer.
    private static bool IsText(SchemaFinding finding)
    {
        return TextPattern().IsMatch(finding.Path);
    }

    [GeneratedRegex("http://[^' ]*", RegexOptions.CultureInvariant)]
    private static partial Regex NamespacePattern();

    [GeneratedRegex("/(p:txBody|a:txBody|c:txPr|c:rich|dgm:t|p:txStyles|p:defaultTextStyle|a:lstStyle|a:p|a:bodyPr|p:ph|p:hf)\\[", RegexOptions.CultureInvariant)]
    private static partial Regex TextPattern();

    private static byte[] Input(string id)
    {
        if (id is "built")
        {
            return TextRoundTripTests.BuildDeck();
        }

        if (id is "matrix")
        {
            return InheritanceMatrixDeck.Build();
        }

        PowerSharp.Testing.Corpus.CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in corpus/.cache; run: " + CorpusApi.FetchCommand);
        }

        return file.ReadAllBytes();
    }

    private static byte[] Save(byte[] input, OoxmlConformance conformance)
    {
        using var presentation = Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx });
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = conformance, ForceRewrite = true } });
        return output.ToArray();
    }
}
