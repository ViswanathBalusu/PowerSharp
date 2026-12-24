// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Aot.Smoke;

/// <summary>Saves a presentation as each OpenDocument format and loads it again (T23.26.03, NFR-ODP-005).</summary>
internal static class OdpSmoke
{
    public static bool Run(ISmokeHost host)
    {
        long start = Stopwatch.GetTimestamp();
        try
        {
            RoundTrip();
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"SMOKE odp PASS {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0}"));
            return true;
        }
#pragma warning disable CA1031 // The smoke app reports any failure of a step.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            host.WriteLine("SMOKE odp FAIL " + exception);
            return false;
        }
    }

    private static void RoundTrip()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape box = slide.Shapes.Shapes.AddAutoShape(
            PresetShape.RoundRectangle,
            new Rect2D(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(6), Length.FromCentimeters(4)),
            "Hello");
        box.Name = "Box";
        foreach (DocumentFormat format in (ReadOnlySpan<DocumentFormat>)[DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp])
        {
            using var stream = new MemoryStream();
            presentation.Save(stream, format);
            stream.Position = 0;
            using var loaded = Presentation.Load(stream);
            if (loaded.SourceFormat != format || loaded.Slides.Count != 1 || loaded.Slides[0].Shapes.FindByName("Box") is not [AutoShape { TextBody: { } body }] || body.GetPlainText() != "Hello")
            {
                throw new InvalidOperationException("The presentation did not come back from " + format + ".");
            }
        }
    }
}
