// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Export.Xps;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Aot.Smoke;

/// <summary>The XPS step of the NativeAOT smoke app (T28.13.03, NFR-XPS-004): a deck is exported in both variants.</summary>
internal static class XpsSmoke
{
    public static bool Run(ISmokeHost host)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        var box = new Rect2D(Length.FromPoints(40), Length.FromPoints(40), Length.FromPoints(300), Length.FromPoints(60));
        _ = slide.Shapes.Shapes.AddTextBox(box, "XPS from a NativeAOT app");
        foreach (XpsVariant variant in (XpsVariant[])[XpsVariant.MsXps, XpsVariant.OpenXps])
        {
            using var output = new MemoryStream();
            XpsExportResult result = presentation.SaveAsXps(output, new XpsExportOptions { Variant = variant });
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"xps {variant}: {result.Summary.PageCount} page, {output.Length} bytes"));
            if (result.Summary.PageCount != 1 || output.Length == 0)
            {
                return false;
            }
        }

        return true;
    }
}
