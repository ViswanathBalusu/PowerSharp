// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Debug;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>The display list of a page of 200 by 100 points, drawn with one pixel per point. The list has y down, so that y of the page is 100 minus y.</summary>
internal sealed partial class ListRun : IDisposable
{
    private readonly BlobStore _blobs = new();

    public ListRun(PdfContentRun run)
    {
        Run = run;
        Images = new ImageStore(run.Document.Document, run.Interpreter.Spaces, _blobs);
        List = new DisplayListAdapter(Images, run.Document.Store.Guard).Convert(run.Page.Marks, ToList, new SizeF(200, 100), 72, new ColorF(1, 1, 1, 1));
    }

    public ListRun(string content, string resources = "", params (string Text, byte[]? Data)[] objects)
        : this(new PdfContentRun(content, resources, null, objects))
    {
    }

    public static PdfMatrix ToList => new(1, 0, 0, -1, 0, 100);

    public PdfContentRun Run { get; }

    public ImageStore Images { get; }

    public DisplayList List { get; }

    public static ManagedRasterBackend CreateRasterizer(BlobStore blobs)
    {
        return new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs }) });
    }

    public ManagedRasterBackend CreateRasterizer()
    {
        return CreateRasterizer(_blobs);
    }

    /// <summary>The commands and resources in the text form of the display list, without the lines of the page and with single spaces.</summary>
    public string Text()
    {
        string text = DisplayListTextWriter.ToText(List);
        return Spaces().Replace(text[text.IndexOf("background", StringComparison.Ordinal)..], " ")["background rgba(1 1 1 1) ".Length..].Trim();
    }

    /// <summary>The colors of pixels in hexadecimal; y is up from the bottom, as on the page.</summary>
    public string Pixels(params (int X, int Y)[] points)
    {
        using RasterIsland island = CreateRasterizer().Render(IslandRequest.ForPage(List, new RectangleF(0, 0, 200, 100), 72), CancellationToken.None);
        return string.Join(' ', points.Select(point => Convert.ToHexString(island.Image.Pixels.Slice(((99 - point.Y) * island.Image.Stride) + (4 * point.X), 3))));
    }

    public void Dispose()
    {
        Run.Dispose();
        _blobs.Dispose();
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();
}
