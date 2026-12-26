// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Aot.Smoke;

/// <summary>The PPT step of the NativeAOT smoke app (T22.27.04, NFR-PPT-005): a presentation is saved as PPT, PPS and POT, loaded, changed, saved and loaded again.</summary>
internal static class PptSmoke
{
    public static bool Run(ISmokeHost host)
    {
        long start = Stopwatch.GetTimestamp();
        try
        {
            foreach (DocumentFormat format in (ReadOnlySpan<DocumentFormat>)[DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot])
            {
                RoundTrip(format);
            }

            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"SMOKE ppt PASS {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0}"));
            return true;
        }
#pragma warning disable CA1031 // The smoke app reports any failure of a step.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            host.WriteLine("SMOKE ppt FAIL " + exception);
            return false;
        }
    }

    private static void RoundTrip(DocumentFormat format)
    {
        byte[] file;
        using (var presentation = Presentation.Create())
        {
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
            AutoShape box = slide.Shapes.Shapes.AddAutoShape(
                PresetShape.RoundRectangle,
                new Rect2D(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(6), Length.FromCentimeters(4)),
                "Hello");
            box.Name = "Box";
            slide.EnsureNotes().Text = "Speak slowly.";
            file = Save(presentation, format);
        }

        byte[] changed;
        using (Presentation loaded = Load(file, format))
        {
            Require(TextOf(loaded) == "Hello" && loaded.Slides[0].EnsureNotes().Text == "Speak slowly.", "The text or the notes did not come back from " + format + ".");
            ((AutoShape)loaded.Slides[0].Shapes.FindByName("Box")[0]).TextBody!.Paragraphs[0].AppendRun(" again");
            changed = Save(loaded, format);
        }

        using Presentation last = Load(changed, format);
        Require(TextOf(last) == "Hello again", "The change is not in the " + format + " file.");
    }

    private static string? TextOf(Presentation presentation)
    {
        return presentation.Slides.Count == 1 && presentation.Slides[0].Shapes.FindByName("Box") is [AutoShape { TextBody: { } body }] ? body.GetPlainText() : null;
    }

    // With a report, whose JSON comes from a source-generated contract.
    private static byte[] Save(Presentation presentation, DocumentFormat format)
    {
        var report = new ConversionReportCollector();
        using var stream = new MemoryStream();
        presentation.Save(stream, format, new SaveOptions { Ppt = new PptSaveOptions { ReportCollector = report } });
        Require(report.Report is { } made && made.ToJson().StartsWith('{'), "There is no report.");
        return stream.ToArray();
    }

    private static Presentation Load(byte[] file, DocumentFormat format)
    {
        var presentation = Presentation.Load(new MemoryStream(file));
        Require(presentation.SourceFormat is DocumentFormat.Ppt || presentation.SourceFormat == format, "The file is no " + format + " file.");
        return presentation;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
