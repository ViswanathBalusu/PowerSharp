// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Export.Svg;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Aot.Smoke;

/// <summary>SVG and EMF export from the published app (T29.17.02, NFR-SVG-006).</summary>
internal static class SvgSmoke
{
    public static bool Run(ISmokeHost host)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        var box = new Rect2D(Length.FromPoints(40), Length.FromPoints(40), Length.FromPoints(300), Length.FromPoints(60));
        _ = slide.Shapes.Shapes.AddTextBox(box, "SVG from a NativeAOT app");

        using var svg = new MemoryStream();
        _ = slide.SaveAsSvg(svg);
        using var emf = new MemoryStream();
        _ = slide.SaveAsEmf(emf);
        host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"svg {svg.Length} bytes, emf {emf.Length} bytes"));
        return svg.Length > 0 && emf.Length > 0;
    }
}
