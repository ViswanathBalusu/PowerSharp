// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Pdf.Images;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Export.Pdf.Shading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Profiles;

/// <summary>
/// Removes the transparency of a page for PDF/A-1 (spec 27 FR-PDF-102, section 6.7): each region with transparent nodes becomes an opaque
/// image of the page up to the last of them. What is painted later stays vector on top, and what was painted earlier stays below, so its
/// text can still be found.
/// </summary>
/// <remarks>
/// <para>
/// A transparent node is a layer with an opacity below 1, a blend mode, a composite operator, a soft mask or effects, or with such a node
/// in it; a paint with an alpha below 1; an image with an alpha that is not just on and off; and everything that would become a raster
/// island with transparent pixels: the gradients that PDF does not have, patterns over the limits (FR-PDF-134), pictures and runs that are
/// drawn as pixels, and scopes that nest too deep.
/// </para>
/// <para>
/// An island is drawn inside the clips that are open around all nodes of its region, where nothing changes outside of them. When the last
/// node is in a clip that another node is not in, the island is drawn after that clip, with everything up to there.
/// </para>
/// </remarks>
/// <param name="materializer">Gives the pixels of images, or <see langword="null"/> to take every image that can have an alpha as transparent.</param>
/// <param name="images">The limits and the files of images.</param>
/// <param name="isRasterized">Tells whether a vector picture is drawn as pixels.</param>
/// <param name="isRasterRun">Tells whether a run is drawn as pixels.</param>
/// <param name="patterns">The limits of patterns, or <see langword="null"/> for none.</param>
internal sealed class TransparencyFlattener(
    IImageMaterializer? materializer,
    PdfImageSettings images,
    Func<ImageResource, bool> isRasterized,
    Func<GlyphRun, bool> isRasterRun,
    PatternLimits? patterns = null)
{
    // Each region copies the page up to its last node, so a page with more of them than this becomes one image.
    private const int MaxRegions = 32;

    private readonly Dictionary<ImageResource, bool> _images = [];
    private DisplayList _page = null!;
    private Dictionary<SubListId, bool> _subLists = [];
    private CancellationToken _ct;

    /// <summary>Flattens a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="settings">How islands are made.</param>
    /// <param name="ct">A token that cancels the work.</param>
    /// <returns>The same page when it has no transparency.</returns>
    public DisplayList Flatten(DisplayList page, in ProfileIslandSettings settings, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        _ct = ct;
        Start(page);
        bool isDeep = NestingFallback.IsNeeded(page);
        if (!isDeep && !HasTiles(page) && !IsTransparent(page.Commands, page.Payloads))
        {
            return page;
        }

        DisplayList source = ProfileIslandPage.Expand(page, settings);
        Start(source);
        List<int> deep = isDeep ? NestingFallback.FindScopes(source) : [];
        if (deep.Count > 0)
        {
            NestingFallback.Report(page, deep.Count, settings.Diagnostics);
        }

        List<Node> nodes = FindNodes(deep);
        if (nodes.Count == 0)
        {
            return page;
        }

        return Write(source, nodes, FindRegions(source, nodes), settings);
    }

    /// <summary>
    /// Merges rectangles that overlap into their common bounds until none overlap (section 6.7 step 3), and all of them into the page when
    /// they cover more than half of it.
    /// </summary>
    /// <param name="bounds">The rectangles.</param>
    /// <param name="page">The page.</param>
    /// <returns>The regions, without a rectangle that is empty or beside the page.</returns>
    public static List<RectangleF> MergeRegions(IEnumerable<RectangleF> bounds, RectangleF page)
    {
        var regions = new List<RectangleF>();
        foreach (RectangleF rectangle in bounds)
        {
            if (RectangleF.Intersect(rectangle, page) is not { IsEmpty: false } region)
            {
                continue;
            }

            for (int i = 0; i < regions.Count; i++)
            {
                if (regions[i].IntersectsWith(region))
                {
                    region = RectangleF.FromEdges(
                        Math.Min(region.Left, regions[i].Left),
                        Math.Min(region.Top, regions[i].Top),
                        Math.Max(region.Right, regions[i].Right),
                        Math.Max(region.Bottom, regions[i].Bottom));
                    regions.RemoveAt(i);
                    i = -1;
                }
            }

            regions.Add(region);
        }

        double area = 0;
        foreach (RectangleF region in regions)
        {
            area += (double)region.Width * region.Height;
        }

        return area > (double)page.Width * page.Height / 2 || regions.Count > MaxRegions ? [page] : regions;
    }

    private static List<Region> FindRegions(DisplayList source, List<Node> nodes)
    {
        var page = new RectangleF(0f, 0f, source.PageSize.Width, source.PageSize.Height);
        var regions = new List<Region>();
        foreach (RectangleF bounds in MergeRegions(nodes.ConvertAll(static node => node.Bounds), page))
        {
            List<Node> inside = nodes.FindAll(node => RectangleF.Intersect(node.Bounds, page) is { IsEmpty: false } && node.Bounds.IntersectsWith(bounds));
            Node last = inside[^1];
            int end = last.End;
            foreach (int clip in last.Clips)
            {
                if (!inside.TrueForAll(node => Array.IndexOf(node.Clips, clip) >= 0))
                {
                    end = ProfileIslandPage.FindEnd(source.Commands, clip);
                    break;
                }
            }

            regions.Add(new Region(bounds, end));
        }

        return regions;
    }

    private static DisplayList Write(DisplayList source, List<Node> nodes, List<Region> regions, in ProfileIslandSettings settings)
    {
        var result = new ProfileIslandPage(source, settings);
        int next = 0;
        for (int i = 0; i < source.CommandCount; i++)
        {
            if (next < nodes.Count && nodes[next].First == i)
            {
                i = nodes[next].End;
                result.CopyWithoutPaint(nodes[next].First, i);
                next++;
            }
            else
            {
                result.Copy(i);
            }

            foreach (Region region in regions)
            {
                if (region.End != i)
                {
                    continue;
                }

                var resolution = IslandResolution.Choose(region.Bounds, settings.Dpi, settings.PixelLimit, settings.Diagnostics, source.Info.Index);
                if (!result.DrawIsland(IslandRequest.ForPage(result.CopyStart(i + 1), region.Bounds, resolution.Dpi), resolution))
                {
                    throw new InvalidOperationException("A transparent node with visible bounds is in a space without area.");
                }
            }
        }

        return result.Builder.Build();
    }

    private void Start(DisplayList page)
    {
        _page = page;
        _subLists = [];
    }

    private List<Node> FindNodes(List<int> deep)
    {
        var nodes = new List<Node>();
        var scopes = new List<int>();
        var transforms = new Stack<Matrix3x2>([Matrix3x2.Identity]);
        ReadOnlySpan<Command> commands = _page.Commands;
        int next = 0;
        for (int i = 0; i < commands.Length; i++)
        {
            _ct.ThrowIfCancellationRequested();
            Opcode opcode = commands[i].Opcode;
            int end = ProfileIslandPage.Opens(opcode) ? ProfileIslandPage.FindEnd(commands, i) : i;
            bool isNode = next < deep.Count && deep[next] == i;
            while (next < deep.Count && deep[next] <= i)
            {
                next++;
            }

            if (isNode || (opcode == Opcode.PushLayer
                ? IsTransparent(commands[i].AsPushLayer(_page.Payloads).Parameters) || IsTransparent(commands[(i + 1)..end], _page.Payloads)
                : IsTransparent(commands[i], _page.Payloads) || IsOverLimit(commands[i], transforms.Peek())))
            {
                List<int> clips = scopes.FindAll(scope => _page.Commands[scope].Opcode is Opcode.PushClip or Opcode.PushClipGlyphs);
                nodes.Add(new Node(i, end, _page.GetCommandBounds(i), [.. clips]));
                i = end;
            }
            else if (ProfileIslandPage.Opens(opcode))
            {
                scopes.Add(i);
                if (opcode == Opcode.PushTransform)
                {
                    transforms.Push(commands[i].AsPushTransform(_page.Payloads).Transform * transforms.Peek());
                }
            }
            else if (ProfileIslandPage.Closes(opcode))
            {
                scopes.RemoveAt(scopes.Count - 1);
                if (opcode == Opcode.PopTransform)
                {
                    _ = transforms.Pop();
                }
            }
        }

        return nodes;
    }

    // Whether a page has patterns, whose size on the page is known only when the sub-lists are expanded, or gradients that may be too much for a shading.
    private bool HasTiles(DisplayList page)
    {
        for (int i = 0; patterns is not null && i < page.Resources.PaintCount; i++)
        {
            if (page.Resources[new PaintId(i)] is PatternPaint or ImagePaint { TileMode: not ImageTileMode.None }
                or LinearGradientPaint { Extend: not ExtendMode.Pad } or RadialGradientPaint { Extend: not ExtendMode.Pad })
            {
                return true;
            }
        }

        for (int i = 0; patterns is not null && i < page.Resources.StrokeCount; i++)
        {
            if (page.Resources[new StrokeId(i)].IsHairline)
            {
                return true;
            }
        }

        return false;
    }

    // FR-PDF-134: whether a command paints with a pattern whose tiles are too small or too many.
    private bool IsOverLimit(Command command, in Matrix3x2 toPage)
    {
        if (patterns is null)
        {
            return false;
        }

        switch (command.Opcode)
        {
            case Opcode.FillPath:
                FillPathView fill = command.AsFillPath();
                return IsOverLimit(fill.Paint, _page.Resources[fill.Path], null, toPage);
            case Opcode.StrokePath:
                StrokePathView stroke = command.AsStrokePath();
                return IsOverLimit(stroke.Paint, _page.Resources[stroke.Path], _page.Resources[stroke.Stroke], toPage);
            case Opcode.DrawGlyphRun:
                DrawGlyphRunView view = command.AsDrawGlyphRun(_page.Payloads);
                return _page.Resources[view.GlyphRun] is GlyphRun run
                    && ((view.FillPaint is { } inner && IsOverLimit(inner, run, null, toPage))
                        || (view.StrokePaint is { } outer && view.Stroke is { } style && IsOverLimit(outer, run, _page.Resources[style], toPage)));
            default:
                return false;
        }
    }

    private bool IsOverLimit(PaintId paint, GlyphRun run, StrokeStyle? style, in Matrix3x2 toPage)
    {
        return _page.Resources[paint] is PatternPaint or LinearGradientPaint or RadialGradientPaint or RectGradientPaint && IsOverLimit(paint, GlyphRunGeometry.GetOutline(run), style, toPage);
    }

    private bool IsOverLimit(PaintId paint, Path path, StrokeStyle? style, in Matrix3x2 toPage)
    {
        if (path.IsEmpty)
        {
            return false;
        }

        RectangleF cover = PatternIslandWriter.GetCover(path, style);
        switch (_page.Resources[paint])
        {
            case PatternPaint pattern:
                return !patterns!.Check(pattern, toPage, cover).IsWithin;
            case ImagePaint { TileMode: not ImageTileMode.None } tiled
                when _page.Resources.Images.TryGet(tiled.Image, out object? resource) && resource is ImageResource image
                    && ImagePaintWriter.TryLayout(tiled, image, path.Bounds, out ImagePaintLayout layout):
                return !patterns!.Check(layout.Period, Matrix3x2.CreateTranslation(layout.Origin) * tiled.Transform, toPage, cover).IsWithin;
            case LinearGradientPaint or RadialGradientPaint or RectGradientPaint:
                return NonSolidPaintRouter.NeedsPixels(_page.Resources[paint], cover, style);
            default:
                return false;
        }
    }

    private bool IsTransparent(ReadOnlySpan<Command> commands, CommandPayloads payloads)
    {
        foreach (Command command in commands)
        {
            if (command.Opcode == Opcode.PushLayer ? IsTransparent(command.AsPushLayer(payloads).Parameters) : IsTransparent(command, payloads))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsTransparent(LayerParams layer)
    {
        return layer.Opacity < 1f || layer.Blend != BlendMode.Normal || layer.Composite != CompositeOperator.SourceOver || layer.Mask is not null
            || layer.Effects is { IsEmpty: false };
    }

    // Whether a command that is not a layer paints with transparency.
    private bool IsTransparent(Command command, CommandPayloads payloads)
    {
        switch (command.Opcode)
        {
            case Opcode.FillPath:
                return IsTransparent(command.AsFillPath().Paint);
            case Opcode.StrokePath:
                return IsTransparent(command.AsStrokePath().Paint);
            case Opcode.DrawImage:
                {
                    DrawImageView view = command.AsDrawImage(payloads);
                    return view.Opacity > 0f && (view.Opacity < 1f || IsTransparent(view.Image));
                }

            case Opcode.DrawGlyphRun:
                {
                    DrawGlyphRunView view = command.AsDrawGlyphRun(payloads);
                    bool isPainted = view.FillPaint is not null || view.StrokePaint is not null;
                    return (view.FillPaint is { } fill && IsTransparent(fill)) || (view.StrokePaint is { } stroke && IsTransparent(stroke))
                        || (isPainted && _page.Resources[view.GlyphRun] is GlyphRun { GlyphCount: > 0 } run && isRasterRun(run));
                }

            case Opcode.DrawList:
                return IsTransparent(command.AsDrawList(payloads).SubList);
            default:
                return false;
        }
    }

    private bool IsTransparent(PaintId id)
    {
        return _page.Resources[id] switch
        {
            SolidPaint solid => solid.Color.A is > 0f and < 1f,
            LinearGradientPaint linear => HasAlpha(linear.Stops),
            RadialGradientPaint radial => HasAlpha(radial.Stops),
            PatternPaint pattern => (pattern.TileSubList is { } tile && IsTransparent(tile)) || (pattern.TileImage is { } image && IsTransparent(image)),
            ImagePaint image => IsTransparent(image.Image),

            // The gradients that become islands, whose edges are not opaque.
            _ => true,
        };
    }

    private static bool HasAlpha(GradientStops stops)
    {
        for (int i = 0; i < stops.Count; i++)
        {
            if (stops[i].Color.A < 1f)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsTransparent(SubListId id)
    {
        if (!_subLists.TryGetValue(id, out bool result))
        {
            SubList content = _page.Resources.SubLists[id];
            result = IsTransparent(content.Commands, content.Payloads);
            _subLists.Add(id, result);
        }

        return result;
    }

    private bool IsTransparent(ImageId id)
    {
        if (!_page.Resources.Images.TryGet(id, out object? resource) || resource is not ImageResource image)
        {
            return true;
        }

        if (image.VectorContent is { } vector)
        {
            return isRasterized(image) || IsTransparent(vector);
        }

        if (!_images.TryGetValue(image, out bool result))
        {
            result = ImageDictionaryPolicy.MayHaveAlpha(image, images.Files?.Invoke(image.Source)) && HasPartialAlpha(image);
            _images.Add(image, result);
        }

        return result;
    }

    // An alpha that is only 0 or 255 becomes a stencil mask, which PDF/A-1 allows.
    private bool HasPartialAlpha(ImageResource image)
    {
        if (materializer is null)
        {
            return true;
        }

        Size2I size = ResolutionPolicy.Cap(
            new Size2I(ResolutionPolicy.Round((double)image.PixelSize.Width * image.Crop.Width), ResolutionPolicy.Round((double)image.PixelSize.Height * image.Crop.Height)),
            images.MaxPixels,
            images.MaxSide);
        using MaterializedImage pixels = materializer.Materialize(image, size, _ct);
        for (int y = 0; y < pixels.Size.Height; y++)
        {
            ReadOnlySpan<byte> row = pixels.Pixels.Slice(y * pixels.Stride, 4 * pixels.Size.Width);
            for (int x = 3; x < row.Length; x += 4)
            {
                if (row[x] is not (0 or 255))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private readonly record struct Node(int First, int End, RectangleF Bounds, int[] Clips);

    private readonly record struct Region(RectangleF Bounds, int End);
}
