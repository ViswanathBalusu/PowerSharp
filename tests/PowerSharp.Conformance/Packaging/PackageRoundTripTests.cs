// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Packaging;

/// <summary>
/// The package-level round trip of the corpus (T06.12.01, TR-PKG-009): every OPC package is opened with <see cref="OpcPackage"/> and saved without a
/// change. <see cref="PackageComparer"/> compares the part sets, content types, relationships and XML content (which includes the MCE content), and
/// every part other than the content types item and the relationships parts is compared byte by byte, because an unchanged part is copied verbatim.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PKG-009")]
public sealed class PackageRoundTripTests
{
    /// <summary>Gets or sets the context, which takes the per-file report.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void OpenAndSave_EveryPackageOfTheCorpus_ChangesNothing()
    {
        var report = new StringBuilder("| File | Outcome | Parts | Detail |\n|---|---|---|---|\n");
        var failed = new List<string>();
        int run = 0;
        foreach (CorpusFile file in CorpusApi.Query("not hostile and not malformed").Where(static f => f.IsCached))
        {
            byte[] input = file.ReadAllBytes();
            if (!IsPackage(input))
            {
                continue;
            }

            TestContext.CancellationToken.ThrowIfCancellationRequested();
            run++;
            (int parts, List<string> problems) = RoundTrip(input);
            if (problems.Count > 0)
            {
                failed.Add(file.Id + ": " + problems[0]);
            }

            _ = report.Append(CultureInfo.InvariantCulture, $"| {file.Id} | {(problems.Count == 0 ? "passed" : "failed")} | {parts} | {string.Join("; ", problems.Take(20)).Replace("|", "\\|", StringComparison.Ordinal).ReplaceLineEndings(" ")} |\n");
        }

        if (run == 0)
        {
            Assert.Inconclusive("No package of the corpus is in the cache (corpus/.cache).");
        }

        string path = Path.Combine(TestContext.TestRunResultsDirectory ?? Path.GetTempPath(), "package-roundtrip.md");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, report.ToString());
        TestContext.AddResultFile(path);
        TestContext.WriteLine($"{run} packages, {failed.Count} failed.");
        Assert.IsEmpty(failed, string.Join(Environment.NewLine, failed));
    }

    private static bool IsPackage(byte[] input)
    {
        if (input.Length < 4 || input[0] != 'P' || input[1] != 'K')
        {
            return false;
        }

        try
        {
            using var zip = new ZipArchive(new MemoryStream(input, writable: false), ZipArchiveMode.Read);
            return zip.Entries.Any(static e => string.Equals(e.FullName, PackageComparer.ContentTypesPlace, StringComparison.OrdinalIgnoreCase));
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static (int Parts, List<string> Problems) RoundTrip(byte[] input)
    {
        byte[] output;
        try
        {
            using var scope = new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(DiagnosticsSinks.Null));
            using var package = OpcPackage.Open(new MemoryStream(input, writable: false), PackageReadOptions.Default, scope);
            using var saved = new MemoryStream();
            package.Save(saved, new PackageWriteOptions(), partOrder: null, scope);
            output = saved.ToArray();
        }
        catch (PowerSharpException exception)
        {
            return (0, [exception.GetType().Name + " " + exception.Code.Value + ": " + exception.Message]);
        }

        List<string> problems = [.. PackageComparer.Compare(input, output).Failures.Select(static f => f.ToString() ?? string.Empty)];
        var before = PackageSnapshot.Read(input);
        var after = PackageSnapshot.Read(output);
        // Relationships parts are not copied verbatim: the writer writes each from the model in one canonical form (FR-PKG-160), and the comparison above checks them.
        foreach (PackagePart part in before.Parts.Values.Where(static p => p.RelationshipSource is null).OrderBy(static p => p.Name, StringComparer.Ordinal))
        {
            if (after.Parts.TryGetValue(part.Name, out PackagePart? other) && !part.Data.AsSpan().SequenceEqual(other.Data))
            {
                problems.Add("the bytes of the unchanged part " + part.Name + " differ");
            }
        }

        return (before.Parts.Count, problems);
    }
}
