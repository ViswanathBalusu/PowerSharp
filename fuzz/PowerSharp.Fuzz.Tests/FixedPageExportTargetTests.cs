// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Pdf;
using PowerSharp.Fuzz.Svg;
using PowerSharp.Fuzz.Xps;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the targets of the fixed-page exports (T27.24.05, TR-PDF-026; T28.12.04, TR-XPS-011; T29.16.04, TR-SVG-009). A finding of a campaign gets a test here.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FixedPageExportTargetTests
{
    public static IEnumerable<int> Seeds()
    {
        return Enumerable.Range(0, 200);
    }

    [TestMethod]
    [DynamicData(nameof(Seeds))]
    [Requirement("TR-PDF-026")]
    public void PdfExport_RandomList_GivesAFileThatTheParserTakes(int seed)
    {
        // Every version, profile and form of the file comes up for one seed in 32.
        using OperationScope scope = Scope();
        FuzzRunResult result = new PdfExportFuzzTarget().Run(PdfExportFuzzTarget.Input(seed, (byte)seed), scope);

        // PDF/A-1 has numbers up to 32,767. A list with coordinates far beyond them is refused, because the file could not claim the standard.
        bool isRefused = (seed & 3) == 3 && result.Digest!.EndsWith("because it has a number beyond the limits.", StringComparison.Ordinal);
        Assert.AreEqual(isRefused ? "rejected-PS2701" : "pdf", result.Outcome, result.Digest);
    }

    [TestMethod]
    [Requirement("TR-PDF-026")]
    public void PdfExport_FileWithADamagedObject_IsAFinding()
    {
        using OperationScope scope = Scope();
        byte[] file = PdfExportFuzzTarget.Export(PdfExportFuzzTarget.Input(1, 0), scope, out _);
        int page = file.AsSpan().IndexOf("/Contents "u8);
        file[page + "/Contents ".Length] = (byte)'9';

        _ = Assert.Throws<InvalidOperationException>(() => PdfExportFuzzTarget.Check(file, isPacked: false, scope));
    }

    // Some lists have effects that are drawn as pictures. With the coverage of the workflow every pixel is counted, and the first list pays for the start of the export as well.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Seeds))]
    [Requirement("TR-XPS-011")]
    public void XpsExport_RandomList_GivesAValidPackage(int seed)
    {
        // The first bit is the variant; shared content for every other seed.
        foreach (int variant in (int[])[0, 1])
        {
            using OperationScope scope = Scope();
            using var package = new MemoryStream();
            package.Write(XpsExportFuzzTarget.Export(XpsExportFuzzTarget.Input(seed, (byte)(variant | (seed & 2))), scope, out _));
            XpsValidation.AssertValid(package, "seed " + seed.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [DynamicData(nameof(Seeds))]
    [Requirement("TR-SVG-009")]
    public void SvgExport_RandomList_GivesWellFormedOutput(int seed)
    {
        Run(seed, emf: false, 0);
        Run(seed, emf: false, (byte)(((seed % 8) * 2) + 2));
    }

    [TestMethod]
    [DynamicData(nameof(Seeds))]
    [Requirement("TR-SVG-009")]
    public void EmfExport_RandomList_GivesWellFormedRecords(int seed)
    {
        Run(seed, emf: true, 0);
    }

    // What the campaigns found, with the memory of the first run before the repair: the outlines of dashes that no one sees (svg-export 63 and 2313, emf-export 63) and the blur of shadows and
    // reflections far beyond the page (xps-export 20), a picture in a stretched space with the resolution of the larger axis in both (svg-export 2031616, stopped by its memory limit).
    [TestMethod]
    [DataRow("svg-export", 2313, 0)]
    [DataRow("svg-export", 63, 63)]
    [DataRow("svg-export", 199, 0)]
    [DataRow("svg-export", 2031616, 4)]
    [DataRow("emf-export", 63, 0)]
    [DataRow("emf-export", 199, 0)]
    [DataRow("xps-export", 20, 0)]
    [Requirement("FR-TST-213")]
    public void AFindingOfTheOracle_StaysFixed(string target, int seed, int choices)
    {
        const long Most = 256L << 20;
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(target, out IFuzzTarget? found));

        FuzzExecution execution = Engine.RunInput(found, SvgExportFuzzTarget.Input(seed, (byte)choices));

        Assert.AreEqual(RunOutcome.Clean, execution.Verdict.Outcome, execution.Verdict.Primary?.Message);
        Assert.IsLessThan(Most, execution.Observation.MemoryBytes);
    }

    private static void Run(int seed, bool emf, byte choices)
    {
        using OperationScope scope = Scope();
        _ = new SvgExportFuzzTarget(emf).Run(SvgExportFuzzTarget.Input(seed, choices), scope);
    }

    private static OperationScope Scope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
    }
}
