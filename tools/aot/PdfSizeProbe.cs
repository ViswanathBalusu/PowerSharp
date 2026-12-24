// The app that tools/aot/PdfSize.cs publishes with and without the PDF export (T27.25.04, NFR-PDF-008): it renders a slide and, with WITH_PDF,
// exports the deck too. Nothing else differs, so the difference of the sizes is what the export adds.
#:project ../../src/PowerSharp/PowerSharp.csproj
#:project ../../src/PowerSharp.Rendering/PowerSharp.Rendering.csproj
#:project ../../src/PowerSharp.Export.Pdf/PowerSharp.Export.Pdf.csproj
#:property PublishAot=true
#:property RestorePackagesWithLockFile=false
#:property TrimMode=full
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:property IlcTreatWarningsAsErrors=true
#:property TrimmerSingleWarn=false
#:property DefineConstants=$(DefineConstants);$(ProbeDefine)

using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
#if WITH_PDF
using PowerSharp.Export.Pdf;
#endif

using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
_ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(40), Length.FromPoints(40), Length.FromPoints(300), Length.FromPoints(60)), "size probe");
using var output = new MemoryStream();
using (RenderedImage image = slide.RenderToImage())
{
    image.Save(output);
}

#if WITH_PDF
_ = presentation.SaveAsPdf(output);
#endif
Console.WriteLine(output.Length);
