// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Export.Pdf.Tests;

/// <summary>Small decks for the tests of the export, and the options that make their files readable.</summary>
internal static partial class TestDeck
{
    /// <summary>Uncompressed, with every object at the top level.</summary>
    public static readonly PdfExportOptions Plain = new()
    {
        Compression = new PdfCompressionOptions { ContentStreams = PdfStreamCompression.None, ObjectStreams = false },
    };

    /// <summary>Creates a deck whose slide n has a text box with the text <c>Slide n</c> and a rectangle that is n points wide.</summary>
    public static Presentation Create(int slides)
    {
        var presentation = Presentation.Create();
        for (int number = 1; number <= slides; number++)
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
            _ = slide.Shapes.Shapes.AddTextBox(Box(10, 10, 300, 40), "Slide " + number.ToString(CultureInfo.InvariantCulture));
            _ = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(100, 100, number, 50));
        }

        return presentation;
    }

    public static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    public static (byte[] File, PdfExportResult Result) Export(Presentation presentation, PdfExportOptions? options = null)
    {
        using var output = new MemoryStream();
        PdfExportResult result = presentation.SaveAsPdf(output, options ?? Plain);
        return (output.ToArray(), result);
    }

    /// <summary>Counts the page objects of a file with top-level objects.</summary>
    public static int CountPages(byte[] file)
    {
        return PagePattern().Count(ExportedPdfText(file));
    }

    public static string ExportedPdfText(byte[] file)
    {
        return System.Text.Encoding.Latin1.GetString(file);
    }

    [GeneratedRegex("/Type/Page/")]
    private static partial Regex PagePattern();
}
