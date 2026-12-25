// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Conformance.Xps;
using PowerSharp.Export.Svg;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Conformance.Svg;

/// <summary>
/// The bytes of SVG and EMF exports across two runs, a child process with another environment and two degrees of parallelism (T29.16.04, spec 29 TR-SVG-007). The hashes
/// for the comparison of the Tier 1 legs are written by <see cref="DeterminismHashTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-SVG-007")]
public sealed class SvgDeterminismTests
{
    internal static readonly DeterminismSubject[] Subjects = [new("export-svg", Svg), new("export-svg-outlines", SvgOutlines), new("export-emf", Emf)];

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Export_GivesTheSameBytesInEveryRun()
    {
        (string, byte[])[] inputs = [("multilingual", XpsDeterminismTests.MultilingualDeck()), ("minimal", MinimalPptx.Transitional())];
        foreach (DeterminismSubject subject in Subjects)
        {
            Assert.IsNull(DeterminismHarness.Run(subject, inputs));
        }
    }

    [TestMethod]
    public void Export_DoesNotDependOnTheDegreeOfParallelism()
    {
        byte[] deck = XpsDeterminismTests.MultilingualDeck();

        CollectionAssert.AreEqual(ExportSvg(deck, SvgTextMode.Text, 1), ExportSvg(deck, SvgTextMode.Text, 4));
        CollectionAssert.AreEqual(ExportEmf(deck, 1), ExportEmf(deck, 4));
    }

    public static byte[] Svg(byte[] input)
    {
        return ExportSvg(input, SvgTextMode.Text, EnvironmentVariation.CurrentMaxDegreeOfParallelism);
    }

    public static byte[] SvgOutlines(byte[] input)
    {
        return ExportSvg(input, SvgTextMode.Outlines, EnvironmentVariation.CurrentMaxDegreeOfParallelism);
    }

    public static byte[] Emf(byte[] input)
    {
        return ExportEmf(input, EnvironmentVariation.CurrentMaxDegreeOfParallelism);
    }

    private static byte[] ExportSvg(byte[] input, SvgTextMode text, int degree)
    {
        using var presentation = Presentation.Load(new MemoryStream(input, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        SvgExportOptions page = SvgExportOptions.Default;
        page = page with
        {
            Text = text,
            Rendering = page.Rendering with { Fonts = DeterminismFonts.Options, Time = new TestClock() },
            Runtime = page.Runtime with { MaxDegreeOfParallelism = degree },
        };
        var output = new MemoryExportOutput();
        _ = presentation.SaveAsSvg(output, new SvgDeckOptions { Svg = page });
        return Join(output);
    }

    private static byte[] ExportEmf(byte[] input, int degree)
    {
        using var presentation = Presentation.Load(new MemoryStream(input, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        EmfExportOptions page = EmfExportOptions.Default;
        page = page with
        {
            Rendering = page.Rendering with { Fonts = DeterminismFonts.Options, Time = new TestClock() },
            Runtime = page.Runtime with { MaxDegreeOfParallelism = degree },
        };
        var output = new MemoryExportOutput();
        _ = presentation.SaveAsEmf(output, new EmfDeckOptions { Emf = page });
        return Join(output);
    }

    // The files of an export with their names, as one array.
    private static byte[] Join(MemoryExportOutput output)
    {
        using var joined = new MemoryStream();
        foreach (KeyValuePair<string, System.ReadOnlyMemory<byte>> file in output.Files)
        {
            joined.Write(Encoding.UTF8.GetBytes(file.Key));
            joined.Write(file.Value.Span);
        }

        return joined.ToArray();
    }
}
