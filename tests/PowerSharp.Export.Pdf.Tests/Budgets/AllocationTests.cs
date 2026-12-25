// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Fonts;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Testing;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Tests.Budgets;

/// <summary>
/// T27.25.03, NFR-PDF-006: what the writer allocates for a typical slide of 40 shapes and 500 glyphs. The display lists are built before. All pages draw the same two pictures and the
/// same font, which are written once: a page costs what a file of eleven pages costs more than a file of one, divided by ten. The slide has a layer with a shadow, which becomes a picture;
/// what the rasterizer allocates for it is measured on its own and is no part of the budget.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class AllocationTests
{
    private const int More = 10;
    private const long Budget = 256 << 10;

    // The surface of the picture and that of the layer in it, 24 MB each: the pool keeps no array above 16 MB. The planes of the shadow and everything else come back to it.
    private const long RasterizerBudget = 64 << 20;

    internal static readonly FontFace Face = CreateFace();

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(120_000)]
    [Requirement("NFR-PDF-006")]
    public void TypicalSlide_StaysUnderTheBudgetOfTheWriter()
    {
        DisplayList[] pages = [.. Enumerable.Range(0, More + 1).Select(static page => TypicalSlideScene.Build(TypicalSlideScene.DefaultSeed + page, Face))];
        _ = Allocated(pages);

        (long Writer, long Rasterizer) one = Allocated(pages[..1]);
        (long Writer, long Rasterizer) all = Allocated(pages);

        long writer = (all.Writer - one.Writer) / More;
        long rasterizer = (all.Rasterizer - one.Rasterizer) / More;
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The writer allocates {writer} bytes per page, the rasterizer {rasterizer}."));
        Assert.IsLessThan(Budget, writer);
        Assert.IsLessThan(RasterizerBudget, rasterizer);
    }

    // The glyphs have the numbers of the characters, as the scene wants them. A provider gives the face its cache of outlines, as the faces of a deck have it.
    private static FontFace CreateFace()
    {
        SyntheticGlyph[] glyphs = [.. Enumerable.Range(0, 128).Select(static code => new SyntheticGlyph(600, code <= ' ' ? [] : [SyntheticTrueTypeFont.Square(50, 0, 300 + code, 700)]))];
        FontFace face = FontFace.Load(SyntheticTrueTypeFont.Build(glyphs: glyphs)).Single();
        _ = FontProvider.Create(new FontOptions { Sources = new FontSources { IncludeSystemFonts = false } }).WithDocumentFonts([face]);
        return face;
    }

    private static (long Writer, long Rasterizer) Allocated(DisplayList[] pages)
    {
        using var output = new MemoryStream(16 * 1024 * 1024);
        using var blobs = new BlobStore();
        var pictures = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs });
        var rasterizer = new MeasuredRasterizer(new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = pictures }));
        PdfDocumentWriterSettings settings = ExportedPdf.Packed with { ImageMaterializer = pictures, IslandRenderer = rasterizer };
        long before = GC.GetAllocatedBytesForCurrentThread();
        ExportedPdf.Export(pages, settings, output);
        return (GC.GetAllocatedBytesForCurrentThread() - before - rasterizer.Allocated, rasterizer.Allocated);
    }

    private sealed class MeasuredRasterizer(ManagedRasterBackend rasterizer) : IRasterIslandRenderer
    {
        public long Allocated { get; private set; }

        public RasterIsland Render(IslandRequest request, CancellationToken ct)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            RasterIsland island = rasterizer.Render(request, ct);
            Allocated += GC.GetAllocatedBytesForCurrentThread() - before;
            return island;
        }
    }
}
