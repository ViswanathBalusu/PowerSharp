// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.SmartArt;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Aot.Smoke;

/// <summary>The SmartArt step of the NativeAOT smoke app (T18.29.05, NFR-SMA-008): a diagram of every layout of the library is created, laid out, drawn, saved and read again.</summary>
internal static class SmartArtSmoke
{
    public static bool Run(ISmokeHost host)
    {
        LayoutServices services = RenderingLayoutServices.Default;
        foreach (SmartArtLayoutInfo info in SmartArtLibrary.BuiltIn.Layouts.Where(static info => info.IsAvailable))
        {
            using var presentation = Presentation.Create();
            Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
            var bounds = new Rect2D(Length.FromPoints(40), Length.FromPoints(40), Length.FromPoints(600), Length.FromPoints(400));
            SmartArtFrame frame = slide.Shapes.Shapes.AddSmartArt(bounds, info.Layout, new SmartArtCreateOptions { Nodes = [new("Plan", [new("First"), new("Second")]), new("Build"), new("Ship")] });
            SmartArtLayoutResult layout = services.SmartArt!.Layout(frame, new SmartArtLayoutRequest { Trace = true }, CancellationToken.None);
            frame.Diagram.RefreshDrawing(services.SmartArt);
            using RenderedImage picture = slide.RenderToImage(new RasterOptions { Width = 320 });

            using var output = new MemoryStream();
            presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Layout = services });
            using var again = Presentation.Load(output.ToArray());
            SmartArtDiagram read = again.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram;
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"smartart {info.Layout}: {layout.Drawing.Shapes.Count} shapes, {layout.Trace!.Entries.Count} steps, {read.Drawing?.Shapes.Count} shapes read"));
            if (layout.Drawing.Shapes.Count < 3 || layout.Diagnostics.Count > 0 || read.Layout != info.Layout || read.DrawingState != SmartArtDrawingState.Fresh || read.Drawing?.Shapes.Count != layout.Drawing.Shapes.Count)
            {
                return false;
            }
        }

        return true;
    }
}
