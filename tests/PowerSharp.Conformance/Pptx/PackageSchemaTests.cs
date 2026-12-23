// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Pdf;
using PowerSharp.Conformance.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// Every part of a saved package is valid against the schemas of its conformance class and the extension schemas of [MS-PPTX] and [MS-ODRAWXML] (T21.17.01, TR-PPTX-004):
/// each file of the corpus in its own variant and class, with every part written again, and decks built through the API. <see cref="StrictSchemaTests"/> does the same for Strict output.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-PPTX-004")]
[Requirement("FR-TST-193")]
[Requirement("FR-TST-194")]
public sealed class PackageSchemaTests
{
    private static readonly string[] s_formats = ["pptx", "pptm", "potx", "potm", "ppsx", "ppsm"];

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

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    /// <summary>The built decks and the manifest ID of each file of the PPTX family that is neither hostile nor malformed.</summary>
    public static IEnumerable<string> Files()
    {
        return [.. s_built.Keys, .. CorpusApi.Query("not hostile and not malformed").Where(static file => s_formats.Contains(file.Format, StringComparer.Ordinal)).Select(static file => file.Id)];
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void PackageWrittenFromTheModel_IsValid(string id)
    {
        IsValid(id, OoxmlConformance.AsLoaded);
    }

    // What the first-edition output leaves out ([MS-OE376]) must not leave an element without what the schema requires. The schemas are those of Transitional, of which it is a subset.
    [TestMethod]
    [Requirement("FR-PPTX-185")]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void PackageWrittenForTheFirstEdition_IsValid(string id)
    {
        IsValid(id, OoxmlConformance.Ecma376First);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void InputWithErrors_IsRecordedInTheManifest(string id)
    {
        SchemaSets sets = SchemaAssert.RequireSchemas();
        if (IsBuilt(id))
        {
            return;
        }

        SchemaFinding[] findings = [.. new SchemaValidator(sets).Validate(new MemoryStream(Read(id))).Findings.Where(static finding => finding.RuleId != SchemaValidator.ExtensionRule)];

        Assert.AreEqual(CorpusApi.Default.Get(id).SchemaValid, findings.Length == 0, $"{id}: {findings.Length} schema errors:\n{string.Join('\n', findings.Take(5))}");
    }

    private void IsValid(string id, OoxmlConformance conformance)
    {
        SchemaSets sets = RequireAllSchemas();
        bool isBuilt = IsBuilt(id);
        byte[] input = Read(id);
        var validator = new SchemaValidator(sets);

        // PowerSharp keeps what it does not change, so an error of the input stays (FR-TST-194). Nothing excuses an error in a deck that is built here.
        HashSet<SchemaFindingKey> known = isBuilt ? [] : [.. validator.Validate(new MemoryStream(input)).Findings.Select(SchemaFindingKey.Of)];
        byte[] written;
        using (var presentation = Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx }))
        {
            written = Save(presentation, conformance);
        }

        SchemaValidationResult result = validator.Validate(new MemoryStream(written));

        TestContext.WriteLine($"{id}: {result.ValidatedParts.Count} parts of the class {result.Conformance}; {result.Findings.Count(finding => known.Contains(SchemaFindingKey.Of(finding)))} errors come from the input.");
        string[] errors = [.. result.Findings.Where(finding => !known.Contains(SchemaFindingKey.Of(finding))).Select(static finding => finding.ToString())];
        Assert.IsEmpty(errors, $"{id}: {errors.Length} schema errors that the input does not have:\n{string.Join('\n', errors.Take(15))}");
    }

    // The schemas of ECMA-376 and those of the extensions: without the second set the test would pass without having looked at the extensions.
    internal static SchemaSets RequireAllSchemas()
    {
        SchemaSets sets = SchemaAssert.RequireSchemas();
        if (sets.ExtensionsFor(ConformanceClass.Transitional) is null)
        {
            Assert.Inconclusive("The extension schemas are not in the cache. Fetch them with: " + PowerSharp.Testing.Suites.ExternalSuites.FetchCommand);
        }

        return sets;
    }

    /// <summary>Tells whether a deck of <see cref="Files"/> is built through the API.</summary>
    internal static bool IsBuilt(string id)
    {
        return s_built.ContainsKey(id);
    }

    /// <summary>Builds or reads a deck of <see cref="Files"/>.</summary>
    internal static byte[] Read(string id)
    {
        if (s_built.TryGetValue(id, out Func<byte[]>? build))
        {
            return build();
        }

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
        presentation.Save(output, presentation.SourceFormat ?? DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = conformance, ForceRewrite = true } });
        return output.ToArray();
    }
}
