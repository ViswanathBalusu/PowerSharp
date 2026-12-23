// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>A page of 200 by 100 points whose marks became shapes on a slide of the same size.</summary>
internal sealed partial class EditableRun : IDisposable
{
    private readonly bool _ownsRun;

    public EditableRun(PdfContentRun run, bool hasRasterizer = true, bool merges = true, PdfImportLimits? limits = null, TextPlanner? text = null, int most = int.MaxValue)
    {
        Run = run;
        Presentation = Presentation.Create();
        Presentation.SetSlideSize(new SlideSize(Length.FromPoints(200), Length.FromPoints(100)));
        Slide = Presentation.Slides.Add(Presentation.Masters[0].Layouts.Single(static layout => layout.Name == "Blank"));
        Images = new ImageStore(run.Document.Document, run.Interpreter.Spaces, Presentation.Blobs);
        LimitGuard guard = run.Document.Store.Guard;
        var raster = new RasterApproximation(hasRasterizer ? ListRun.CreateRasterizer(Presentation.Blobs) : null, Images, guard, new PagePictureOptions(144));
        Plan = new EditableStrategy(Images, Presentation.Images, raster, limits ?? PdfImportLimits.Default, guard) { MergePaths = merges, Text = text }
            .Plan(run.Page.Marks, new PagePlacement(ListRun.ToList, new PdfRectangle(0, 0, 200, 100), new SizeF(200, 100)));
        Counts = Plan.AddTo(Slide.Shapes.Shapes, most);
    }

    public EditableRun(string content, string resources = "", bool hasRasterizer = true, bool merges = true, params (string Text, byte[]? Data)[] objects)
        : this(new PdfContentRun(content, resources, null, objects), hasRasterizer, merges)
    {
        _ownsRun = true;
    }

    public PdfContentRun Run { get; }

    public Presentation Presentation { get; }

    public Slide Slide { get; }

    public ImageStore Images { get; }

    public EditablePlan Plan { get; }

    public EditableCounts Counts { get; }

    public IReadOnlyList<Shape> Shapes => [.. Slide.Shapes.Shapes];

    public string Names => string.Join('|', Shapes.Select(static shape => shape.Name));

    /// <summary>The kinds in the names of the shapes.</summary>
    public string Kinds => string.Join('|', Shapes.Select(static shape => shape.Name![..shape.Name!.LastIndexOf(' ')]));

    /// <summary>The shapes of the saved slide without the prefixes and declarations of namespaces.</summary>
    public string[] Xml()
    {
        using MemoryStream file = Save();
        using var archive = new ZipArchive(file);
        using Stream part = archive.GetEntry("ppt/slides/slide1.xml")!.Open();
        XElement tree = XDocument.Load(part).Descendants().Single(static element => element.Name.LocalName == "spTree");
        return [.. tree.Elements().Where(static element => element.Name.LocalName is "sp" or "cxnSp" or "pic").Select(static element => Declarations().Replace(element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting), ""))];
    }

    /// <summary>The names of the media parts.</summary>
    public string Media()
    {
        using MemoryStream file = Save();
        using var archive = new ZipArchive(file);
        return string.Join('|', archive.Entries.Select(static entry => entry.FullName).Where(static name => name.StartsWith("ppt/media/", StringComparison.Ordinal)).Order());
    }

    /// <summary>Asserts that the slide looks like the page.</summary>
    public void AssertLooksLikePage(double similarity = 0.99, double error = 1.5)
    {
        using var list = new ListRun(Run);
        RgbaImage expected = Draw(list.List, list.CreateRasterizer());
        RgbaImage actual = DrawSlide();
        double sum = 0;
        for (int i = 0; i < expected.Pixels.Length; i++)
        {
            sum += Math.Abs(expected.Pixels[i] - actual.Pixels[i]);
        }

        double mean = sum / (expected.Pixels.Length / 4 * 3);
        double ssim = Ssim.Compute(expected, actual);
        Assert.IsTrue(ssim >= similarity && mean <= error, $"SSIM {ssim:0.####}, mean error {mean:0.###}. Shapes: {Names}");
    }

    public RgbaImage DrawSlide()
    {
        return Draw(Slide.BuildDisplayList(), ListRun.CreateRasterizer(Presentation.Blobs));
    }

    public void Dispose()
    {
        Presentation.Dispose();
        if (_ownsRun)
        {
            Run.Dispose();
        }
    }

    private static RgbaImage Draw(DisplayList list, ManagedRasterBackend backend)
    {
        using RasterIsland island = backend.Render(IslandRequest.ForPage(list, new RectangleF(0, 0, list.PageSize.Width, list.PageSize.Height), 144), CancellationToken.None);
        int row = 4 * island.PixelSize.Width;
        byte[] pixels = new byte[row * island.PixelSize.Height];
        for (int y = 0; y < island.PixelSize.Height; y++)
        {
            island.Image.Pixels.Slice(y * island.Image.Stride, row).CopyTo(pixels.AsSpan(y * row));
        }

        return RgbaImage.FromPremultiplied(island.PixelSize.Width, island.PixelSize.Height, pixels).Over(255);
    }

    private MemoryStream Save()
    {
        var file = new MemoryStream();
        Presentation.Save(file, DocumentFormat.Pptx);
        file.Position = 0;
        return file;
    }

    [GeneratedRegex(" xmlns(:\\w+)?=\"[^\"]*\"|(?<=</?)\\w+:", RegexOptions.CultureInvariant)]
    private static partial Regex Declarations();
}
