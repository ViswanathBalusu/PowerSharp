// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Export.Xps;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Conformance.Xps;

/// <summary>
/// The bytes of XPS packages across two runs, a child process with another environment and two degrees of parallelism (T28.12.03, spec 28 TR-XPS-004). The hashes for the
/// comparison of the Tier 1 legs are written by <see cref="DeterminismHashTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-XPS-004")]
public sealed class XpsDeterminismTests
{
    internal static readonly DeterminismSubject[] Subjects = [new("export-xps-ms", MsXps), new("export-xps-open", OpenXps)];

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Export_GivesTheSameBytesInEveryRun()
    {
        (string, byte[])[] inputs = [("multilingual", MultilingualDeck()), ("minimal", MinimalPptx.Transitional())];
        foreach (DeterminismSubject subject in Subjects)
        {
            Assert.IsNull(DeterminismHarness.Run(subject, inputs));
        }
    }

    [TestMethod]
    [DataRow(XpsVariant.MsXps)]
    [DataRow(XpsVariant.OpenXps)]
    public void Export_DoesNotDependOnTheDegreeOfParallelism(XpsVariant variant)
    {
        byte[] deck = MultilingualDeck();

        CollectionAssert.AreEqual(Export(deck, variant, 1), Export(deck, variant, 4));
    }

    /// <summary>A deck of several slides with text of several scripts, in the fonts of the test set. Its clock stands still, so that it is the same in each run.</summary>
    internal static byte[] MultilingualDeck()
    {
        using var presentation = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        string[] texts =
        [
            "Office affairs: the first efficient waffle, \u00C5ngstr\u00F6m",
            "\u0428\u0438\u0440\u043E\u043A\u0430\u044F \u044D\u043B\u0435\u043A\u0442\u0440\u0438\u0444\u0438\u043A\u0430\u0446\u0438\u044F",
            "\u4E2D\u6587\u6587\u672C\u6D4B\u8BD5 \u65E5\u672C\u8A9E",
            "\u0627\u0644\u0633\u0644\u0627\u0645 \u0639\u0644\u064A\u0643\u0645",
            "\u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD",
        ];
        foreach (string text in texts)
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
            var box = new Rect2D(Length.FromPoints(20), Length.FromPoints(20), Length.FromPoints(600), Length.FromPoints(100));
            _ = slide.Shapes.Shapes.AddTextBox(box, text);
        }

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    public static byte[] MsXps(byte[] input)
    {
        return Export(input, XpsVariant.MsXps, EnvironmentVariation.CurrentMaxDegreeOfParallelism);
    }

    public static byte[] OpenXps(byte[] input)
    {
        return Export(input, XpsVariant.OpenXps, EnvironmentVariation.CurrentMaxDegreeOfParallelism);
    }

    private static byte[] Export(byte[] input, XpsVariant variant, int degree)
    {
        using var presentation = Presentation.Load(new MemoryStream(input, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        var defaults = new XpsExportOptions { Variant = variant };
        XpsExportOptions options = defaults with
        {
            Rendering = defaults.Rendering with { Fonts = DeterminismFonts.Options, Time = new TestClock() },
            Runtime = defaults.Runtime with { MaxDegreeOfParallelism = degree },
        };
        using var output = new MemoryStream();
        _ = presentation.SaveAsXps(output, options);
        return output.ToArray();
    }
}
