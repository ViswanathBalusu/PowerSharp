// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Tests.Conversion;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Import.Pdf.Tests.Limits.HostileFiles;

namespace PowerSharp.Import.Pdf.Tests.Limits;

/// <summary>
/// One file for every limit of spec 31 section 8.2 that exceeds it (T31.23.01): the import does what the table says, within bounded time and memory. The memory is what the
/// thread allocates in all, which is never less than the most that it holds at one time.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-500")]
[Requirement("TR-IMP-016")]
public sealed class PdfLimitTests
{
    private const long Mebibyte = 1024 * 1024;

    // Far more than the slowest of them needs, and less than the limit of a test.
    private static readonly TimeSpan s_maxTime = TimeSpan.FromSeconds(8);

    // The limits that a file of a reasonable size can exceed keep their defaults; the others are lowered.
    private static readonly Dictionary<PdfLimitKind, LimitCase> s_cases = new()
    {
        [PdfLimitKind.MaxFileBytes] = new(() => Pages(Area), new() { MaxFileBytes = 100 }),
        [PdfLimitKind.MaxObjects] = new(() => WithObjects(Area, [.. Enumerable.Range(0, 200).Select(static _ => ("[]", (byte[]?)null))]), new() { MaxObjects = 100 }),
        [PdfLimitKind.MaxXrefSections] = new(() => Sections(1_500), Shapes: 1),
        [PdfLimitKind.MaxTrailerScanBytes] = new(() => [.. Sections(1), .. Enumerable.Repeat((byte)' ', 5_000)], new() { MaxTrailerScanBytes = 2_000 }, Shapes: 1, Code: "PS3101"),
        [PdfLimitKind.MaxRepairScanBytes] = new(() => Pages(Area), new() { MaxRepairScanBytes = 100 }),
        [PdfLimitKind.MaxObjectNesting] = new(() => Page(Area, "/X " + new string('[', 200_000)), Shapes: 1),
        [PdfLimitKind.MaxStringBytes] = new(() => Page(Area, $"/Font << /F << /Type /Font /Subtype /Type1 /BaseFont /{new string('A', 5_000)} >> >>", "BT /F 9 Tf (A) Tj ET"), new() { MaxStringBytes = 1_000 }, Shapes: 2),
        [PdfLimitKind.MaxStreamDecodedBytes] = new(() => Flate(Area + new string(' ', 100_000) + Area), new() { MaxStreamDecodedBytes = 1_000 }, Shapes: 1),
        [PdfLimitKind.MaxTotalDecodedBytes] = new(() => Flate(Area + new string(' ', 100_000)), new() { MaxTotalDecodedBytes = 50_000 }),
        [PdfLimitKind.MaxDecompressionRatio] = new(() => Flate(Area + new string(' ', 40_000_000) + Area), Shapes: 1, MaxMebibytes: 128),
        [PdfLimitKind.MaxObjectStreamObjects] = new(() => WithObjects(Area, ("<< /Type /ObjStm /N 2000000000 /First 10 >>", "6 0 7 2   1 2"u8.ToArray())), Shapes: 1),
        [PdfLimitKind.MaxPages] = new(() => Pages([.. Enumerable.Repeat(Area, 4)]), new() { MaxPages = 3 }),
        [PdfLimitKind.MaxPageTreeNodes] = new(
            () => PdfTestDocument.File(("<< /Pages 2 0 R >>", null), ($"<< /Type /Pages /Kids [{Repeat("3 0 R ", 5_000)}] >>", null), ("<< /Type /Page >>", null)), new() { MaxPageTreeNodes = 1_000 }),
        [PdfLimitKind.MaxOperatorsPerPage] = new(() => FormBomb(30), new() { MaxOperatorsPerPage = 200_000 }, MaxMebibytes: 400),
        [PdfLimitKind.MaxGraphicsStateDepth] = new(() => Pages(Area + Repeat("q ", 200_000) + Area), Shapes: 1),
        [PdfLimitKind.MaxFormDepth] = new(() => WithObjects(Area + "/F Do", "/XObject << /F 5 0 R >>", [.. Enumerable.Range(6, 100).Select(static next => Form(next, "/F Do"))]), Shapes: 1),
        [PdfLimitKind.MaxType3Depth] = new(() => WithObjects("BT /F 9 Tf (a) Tj ET", "/Font << /F 5 0 R >>", [.. Enumerable.Range(0, 20).SelectMany(static i => Type3(5 + (2 * i)))]), Shapes: 1, Mode: PdfImportMode.Picture),
        [PdfLimitKind.MaxPatternDepth] = new(() => WithObjects("/Pattern cs /P scn 0 0 9 9 re f", "/Pattern << /P 5 0 R >>", [.. Enumerable.Range(6, 20).Select(static next => Pattern(next))]), Shapes: 1),
        [PdfLimitKind.MaxImagePixels] = new(
            () => WithObjects("200 0 0 100 0 0 cm /I Do", "/XObject << /I 5 0 R >>", ("<< /Subtype /Image /Width 6000 /Height 6000 /ColorSpace /DeviceGray /BitsPerComponent 1 >>", new byte[100_000])),
            new() { MaxImagePixels = 10_000 }, Shapes: 1),
        [PdfLimitKind.MaxFunctionSamples] = new(() => Shading("<< /FunctionType 0 /Domain [0 1] /Range [0 1 0 1 0 1] /Size [2000000000] /BitsPerSample 8 >>", new byte[100]), Shapes: 1, Code: "PS3104"),
        [PdfLimitKind.MaxType4Operations] = new(
            () => Shading("<< /FunctionType 4 /Domain [0 1] /Range [0 1 0 1 0 1] >>", Encoding.ASCII.GetBytes("{" + Repeat("dup pop ", 60_000) + "dup dup}")), Shapes: 1, Code: "PS3104"),
        [PdfLimitKind.MaxCMapRanges] = new(() => TextWithMap(Repeat("1 beginbfrange <00> <10> <0041> endbfrange ", 5_000)), new() { MaxCMapRanges = 100 }, Shapes: 1),
        [PdfLimitKind.MaxFonts] = new(
            () => Page(string.Empty, "/Font << " + Join(100, static i => $"/F{i} << /Type /Font /Subtype /Type1 /BaseFont /N{i} >> ") + ">>", "BT " + Join(100, static i => $"/F{i} 9 Tf (A) Tj ") + "ET"),
            new() { MaxFonts = 10 }, Shapes: 1),
        [PdfLimitKind.MaxGlyphsPerPage] = new(
            () => Page(string.Empty, "/Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >>", "BT /F 9 Tf " + Repeat("(AAAAAAAAAA) Tj ", 10_000) + "ET"),
            new() { MaxGlyphsPerPage = 1_000 }, Shapes: 1),
        [PdfLimitKind.MaxTableCells] = new(() => Table(120), Code: null, MaxMebibytes: 128),
        [PdfLimitKind.MaxPathStepsPerPage] = new(() => Pages(Star(400) + " W n " + Star(400) + " f"), new() { MaxPathStepsPerPage = 1_000 }, Shapes: 1),
    };

    public static IEnumerable<object[]> Kinds => Enum.GetValues<PdfLimitKind>().Select(static kind => new object[] { kind });

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void AFileAboveTheLimit_DoesWhatTheTableSays(PdfLimitKind kind)
    {
        LimitCase test = s_cases[kind];
        byte[] file = test.File();
        PdfImportLimits limits = test.Limits ?? PdfImportLimits.Default;
        using var presentation = Presentation.Create();
        var options = new PdfImportOptions { Limits = limits, Mode = test.Mode, DetectTables = true, ResizeSlides = true, Rasterizer = ListRun.CreateRasterizer };
        PdfImportResult? result = null;
        ResourceLimitExceededException? thrown = null;

        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        try
        {
            result = PdfImporter.ImportPages(presentation, file, options);
        }
        catch (ResourceLimitExceededException exception)
        {
            thrown = exception;
        }

        TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
        double allocated = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)Mebibyte;
        Console.WriteLine($"{kind}: {file.Length / 1024} KiB, {allocated:0.0} MiB, {elapsed.TotalMilliseconds:0} ms");

        if (limits[kind].OnExcess == Primitives.Limits.LimitAction.Fail)
        {
            Assert.IsNotNull(thrown, "The import goes on.");
            Assert.AreEqual("PdfImportLimits." + kind, thrown.LimitId.Name);
            Assert.AreEqual(limits[kind].Value, thrown.ConfiguredValue);
            Assert.IsGreaterThan(thrown.ConfiguredValue, thrown.ObservedValue);
            Assert.IsEmpty(presentation.Slides, "A failed import changes nothing.");
        }
        else
        {
            Assert.IsNull(thrown, thrown?.Message);
            string codes = Codes(result!);
            if (test.Code is not null)
            {
                Assert.IsTrue(result!.Report.DiagnosticCounts.ContainsKey(test.Code), codes);
            }

            if (test.Shapes >= 0)
            {
                Assert.HasCount(test.Shapes, result!.Slides[0].Shapes.Shapes, codes);
            }

            Assert.IsFalse(result!.Slides[0].Shapes.Shapes.Any(static shape => shape is GraphicFrame));
        }

        Assert.IsLessThan(test.MaxMebibytes, allocated, "Memory in MiB.");
        Assert.IsLessThan(s_maxTime, elapsed);
    }

    [TestMethod]
    public void TheSameFiles_AreWholeWithinTheLimits()
    {
        // What is missing above is missing because of the limit, and not because of the file.
        Assert.AreEqual((1, string.Empty), Import(Sections(1_000)));
        Assert.AreEqual((1, "PS3104:1"), Import([.. Sections(1), .. Enumerable.Repeat((byte)' ', 5_000)]));
        Assert.AreEqual((2, "PS3101:1"), Import(Flate(Area + new string(' ', 100_000) + "1 0 0 rg 60 10 20 20 re f")));
        Assert.AreEqual((4, "PS3101:1"), Import(FormBomb(2)));
    }

    private static (int Shapes, string Codes) Import(byte[] file)
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, file, new PdfImportOptions { MergePaths = false });
        return (result.Slides[0].Shapes.Shapes.Count, Codes(result));
    }

    private static string Codes(PdfImportResult result)
    {
        return string.Join(' ', result.Report.DiagnosticCounts.Select(static pair => pair.Key + ":" + pair.Value));
    }

    /// <summary>A file that exceeds a limit.</summary>
    /// <param name="File">Writes it.</param>
    /// <param name="Limits">The limits; the defaults when there are none.</param>
    /// <param name="Shapes">The shapes of the slide, or -1 when they do not matter.</param>
    /// <param name="Code">The diagnostic, for limits that do not throw.</param>
    /// <param name="Mode">The mode.</param>
    /// <param name="MaxMebibytes">The most memory.</param>
    private sealed record LimitCase(
        Func<byte[]> File, PdfImportLimits? Limits = null, int Shapes = -1, string? Code = "PS3119", PdfImportMode Mode = PdfImportMode.Editable, double MaxMebibytes = 64);
}
