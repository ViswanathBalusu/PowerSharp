// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

// Not "Primitives": the tests of this project name PowerSharp.Primitives by its last part.
namespace PowerSharp.Conformance.SimpleValues;

/// <summary>
/// The scan of the round-trip corpus (T04.12.01, TR-CORE-006): every color element and every value of a simple type of spec 04 section 5.3 is parsed, the counts of each type and status are
/// written to the test output and to <c>value-corpus-scan.tsv</c>, and an invalid value fails the test unless its file is tagged <c>malformed</c>. The nightly job runs it over the whole cache.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-CORE-006")]
public sealed class ValueCorpusScan
{
    private static readonly string[] s_formats = ["pptx", "pptm", "potx", "potm", "ppsx", "ppsm"];

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void EveryValueOfTheCorpus_IsUnderstood()
    {
        var scanner = new ValueCorpusScanner(SchemaAssert.RequireSchemas());
        PowerSharp.Testing.Corpus.CorpusFile[] files = [.. CorpusApi.Query("not hostile").Where(static file => s_formats.Contains(file.Format, StringComparer.Ordinal))];
        if (files.FirstOrDefault(static file => !file.IsCached) is { } missing)
        {
            Assert.Inconclusive(missing.Id + " is not in corpus/.cache; run: " + CorpusApi.FetchCommand);
        }

        var total = new ValueScanResult();
        List<string> unexplained = [];
        foreach (PowerSharp.Testing.Corpus.CorpusFile file in files)
        {
            ValueScanResult result = scanner.Scan(file.ReadAllBytes());
            total.Add(result);
            if (!file.HasTag("malformed"))
            {
                unexplained.AddRange(result.Invalid.Select(invalid => string.Create(CultureInfo.InvariantCulture, $"{file.Id} {invalid.Part}({invalid.Line}) {invalid.Place}: '{invalid.Value}' is no {invalid.Type}")));
            }
        }

        string report = string.Create(CultureInfo.InvariantCulture, $"{files.Length} files, {total.Parts} parts, {total.Counts.Values.Sum()} values\n{total.ToReport()}\nElements without a declaration where they stand: {string.Join(' ', total.Undeclared)}\n");
        TestContext.WriteLine(report);
        string path = Path.Combine(TestContext.TestRunResultsDirectory ?? Path.GetTempPath(), "value-corpus-scan.tsv");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, report);
        TestContext.AddResultFile(path);

        Assert.IsEmpty(unexplained, $"{unexplained.Count} invalid values in files that are not tagged malformed:\n{string.Join('\n', unexplained.Take(20))}");
        foreach (string type in new[] { "ST_Coordinate", "ST_PositiveCoordinate", "ST_HexColorRGB", "xsd:boolean", "color schemeClr", "color srgbClr" })
        {
            Assert.IsTrue(total.Counts.ContainsKey((type, ValueParseStatus.Ok)), "The scan saw no value of the type " + type + ": it does not look at what it should.");
        }
    }
}
