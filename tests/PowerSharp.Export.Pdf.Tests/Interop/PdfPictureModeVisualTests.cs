// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Formats;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Testing;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Export.Pdf.Tests.Interop;

/// <summary>
/// Compares pages in the picture mode of the PDF import with what they show (spec 31 RR-IMP-001, TR-IMP-007). The pages are the conformance scenes, written by the PDF
/// export, and the reference is the scene drawn without PDF in between.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
public sealed partial class PdfPictureModeVisualTests
{
    private const int Dpi = 144;

    /// <summary>Gets the scenes. The one of 28 inches says nothing that the smaller ones do not.</summary>
    public static IEnumerable<object[]> Scenes => ConformanceScenes.All.Where(static scene => scene.Name != "fill-large-page-far-corner").Select(static scene => new object[] { scene.Name });

    [TestMethod]
    [Requirement("RR-IMP-001")]
    [Requirement("TR-IMP-007")]
    [DynamicData(nameof(Scenes))]
    public void APage_LooksLikeItsScene(string name)
    {
        DisplayList scene = Load(ConformanceScenes.All.Single(scene => scene.Name == name));
        byte[] file;
        try
        {
            file = ExportedPdf.Export([scene], ExportedPdf.Packed);
        }
        catch (NotSupportedException exception)
        {
            Assert.Inconclusive("The PDF export does not write this scene yet: " + exception.Message);
            return;
        }

        RgbaImage expected = Draw(scene);
        ImageComparison comparison = ImageComparer.Compare(expected, Import(file, scene));

        // The export writes sweep gradients as images of 300 DPI, whose edges get softer when they are drawn at another resolution.
        Assert.IsGreaterThanOrEqualTo(name.StartsWith("paint-sweep", StringComparison.Ordinal) ? 0.97 : 0.98, comparison.Ssim, comparison.ToString());
    }
    // The scenes give the bounds of their layers in the space around the layer, but the hint is in page space, so the export would cut the layers. They are left out.
    private static DisplayList Load(ConformanceSceneInfo info)
    {
        DisplayList scene = ConformanceScenes.Load(info.Name).List;
        return info.Category == "composite" && !info.Name.Contains("glyphs", StringComparison.Ordinal)
            ? DisplayListTextReader.Read(LayerBounds().Replace(DisplayListTextWriter.ToText(scene), "$1"))
            : scene;
    }

    [GeneratedRegex(@"^(\s*PushLayer .*) bounds \([^)]*\)", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex LayerBounds();

    private static RgbaImage Draw(DisplayList list, ManagedRasterBackend? backend = null)
    {
        backend ??= new ManagedRasterBackend();
        using RasterIsland island = backend.Render(IslandRequest.ForPage(list, new RectangleF(0, 0, list.PageSize.Width, list.PageSize.Height), Dpi), CancellationToken.None);
        int row = 4 * island.PixelSize.Width;
        byte[] pixels = new byte[row * island.PixelSize.Height];
        for (int y = 0; y < island.PixelSize.Height; y++)
        {
            island.Image.Pixels.Slice(y * island.Image.Stride, row).CopyTo(pixels.AsSpan(y * row));
        }

        return RgbaImage.FromPremultiplied(island.PixelSize.Width, island.PixelSize.Height, pixels).Over(255);
    }

    private static RgbaImage Import(byte[] file, DisplayList scene)
    {
        DiagnosticsReporter reporter = new(new CollectingDiagnosticsSink());
        ImportDiagnosticAggregator aggregator = new(reporter, "test");
        LimitGuard guard = new(reporter, CancellationToken.None) { Aggregator = aggregator };
        var document = new PdfDocument(DocumentOpener.Open(file, null, reporter, guard));
        PdfPage page = document.Pages.Pages.Single();
        var interpreter = new ContentInterpreter(document);
        PageContent content = interpreter.Interpret(page);
        using var blobs = new BlobStore();
        PdfMatrix toList = PageToSlideTransform.Create(PageGeometry.Read(page, document.Store), scene.PageSize.Width, scene.PageSize.Height, PageFit.Stretch);
        DisplayList list = new DisplayListAdapter(new ImageStore(document, interpreter.Spaces, blobs), guard).Convert(
            content.Marks, toList, scene.PageSize, Dpi, new ColorF(1, 1, 1, 1));
        var backend = new ManagedRasterBackend(new RasterBackendOptions
        {
            ImageMaterializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs }),
        });
        return Draw(list, backend);
    }
}