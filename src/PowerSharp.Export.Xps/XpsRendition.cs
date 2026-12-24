// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using PowerSharp.Export.Xps.Fonts;
using PowerSharp.Export.Xps.Images;
using PowerSharp.Export.Xps.Text;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Export.Xps;

/// <summary>A page whose markup is written, held until the fonts and images are named.</summary>
internal sealed record XpsHeldPage(byte[] Markup, int[] Fonts, int[] Images, string? Dictionary);

/// <summary>The state of one export that its writers share: the fonts, the images, the raster backend and the resources of the current page.</summary>
internal sealed partial class XpsRendition
{
    private readonly SortedSet<int> _pageFonts = [];
    private readonly SortedSet<int> _pageImages = [];
    private readonly Dictionary<(DisplayList Page, SubListId Id), bool> _subLists = [];
    private readonly Func<ManagedRasterBackend> _createBackend;
    private ManagedRasterBackend? _backend;

    public XpsRendition(
        XpsExportOptions options,
        DiagnosticsReporter reporter,
        XpsFontRegistry fonts,
        XpsImageRegistry images,
        Func<ManagedRasterBackend> createBackend,
        bool isPackage = true)
    {
        Options = options;
        Reporter = reporter;
        Fonts = fonts;
        Images = images;
        Embedding = new XpsEmbeddingPolicy(options.Fonts.Restricted, reporter, isPackage);
        _createBackend = createBackend;
    }

    public XpsExportOptions Options { get; }

    public DiagnosticsReporter Reporter { get; }

    public XpsFontRegistry Fonts { get; }

    public XpsImageRegistry Images { get; }

    public XpsEmbeddingPolicy Embedding { get; }

    /// <summary>Gets a value that tells whether all text is drawn as outlines and no font is used, not even for text that is not seen.</summary>
    public bool OutlinesText { get; init; }

    public ManagedRasterBackend Backend => _backend ??= _createBackend();

    /// <summary>The families whose text was drawn as outlines.</summary>
    public HashSet<string> OutlinedFonts { get; } = new(StringComparer.Ordinal);

    public int RasterIslands { get; set; }

    public long RasterIslandPixels { get; set; }

    public static bool IsVisible(Paint paint)
    {
        return paint is not SolidPaint solid || XpsBrushWriter.IsVisible(solid.Color);
    }

    public void UseFont(XpsFont font)
    {
        _ = _pageFonts.Add(font.Index);
    }

    public void UseImage(int index)
    {
        _ = _pageImages.Add(index);
    }

    /// <summary>The content handler of the emitters: glyph runs and images.</summary>
    public bool Write(XpsPageEmitter emitter, Command command, DisplayList page, CommandPayloads payloads)
    {
        switch (command.Opcode)
        {
            case Opcode.DrawGlyphRun:
                GlyphsWriter.Write(this, emitter, command.AsDrawGlyphRun(payloads), page);
                return true;
            case Opcode.DrawImage:
                XpsImagePlacement.Draw(this, emitter, command.AsDrawImage(payloads), page);
                return true;
            default:
                return false;
        }
    }

    public XpsImageSource ResolveTile(DisplayList page, ImageId image)
    {
        return XpsImagePlacement.Tile(this, page, image);
    }

    public bool SubListNeeds(DisplayList page, SubListId id, SubList list, int depth)
    {
        if (!_subLists.TryGetValue((page, id), out bool needs))
        {
            _subLists.Add((page, id), false);
            foreach (Command command in list.Commands)
            {
                if (XpsRasterIslandWriter.Needs(this, page, command, list.Payloads, depth))
                {
                    needs = true;
                    break;
                }
            }

            _subLists[(page, id)] = needs;
        }

        return needs;
    }

    /// <summary>Takes the markup of the page that was just written, with the resources that it uses.</summary>
    public XpsHeldPage Hold(MemoryStream markup, string? dictionary)
    {
        using var compressed = new MemoryStream();
        using (var deflate = new DeflateStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            deflate.Write(markup.GetBuffer(), 0, (int)markup.Length);
        }

        var held = new XpsHeldPage(compressed.ToArray(), [.. _pageFonts], [.. _pageImages], dictionary);
        _pageFonts.Clear();
        _pageImages.Clear();
        _subLists.Clear();
        return held;
    }

    /// <summary>Writes a held page with the names of its fonts and images, and its relationships (FR-XPS-016).</summary>
    public void Release(XpsPackageWriter package, int number, XpsHeldPage held, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        byte[] markup = Resolve(held, static part => part);
        using (Stream entry = package.BeginPage(number))
        {
            entry.Write(markup);
        }

        var resources = new SortedSet<string>(StringComparer.Ordinal);
        foreach (int font in held.Fonts)
        {
            _ = resources.Add(Fonts.Fonts[font].PartName);
        }

        foreach (int image in held.Images)
        {
            _ = resources.Add(Images.Renditions[image].PartName);
        }

        if (held.Dictionary is not null)
        {
            _ = resources.Add(held.Dictionary);
        }

        if (resources.Count != 0)
        {
            _ = package.WritePageRelationships(number, resources);
        }
    }

    /// <summary>Gets the markup of a held page with the names of its fonts and images.</summary>
    /// <param name="held">The page.</param>
    /// <param name="getUri">Gets the URI that the page has for a part.</param>
    public byte[] Resolve(XpsHeldPage held, Func<string, string> getUri)
    {
        using var deflate = new DeflateStream(new MemoryStream(held.Markup), CompressionMode.Decompress);
        using var reader = new StreamReader(deflate, Encoding.UTF8);
        return Encoding.UTF8.GetBytes(Token().Replace(reader.ReadToEnd(), match => Name(match, getUri)));
    }

    // A quotation mark inside an attribute value is written as an entity, so only the writers' own attributes match.
    [GeneratedRegex("(?<name>FontUri|ImageSource|Viewbox)=\"~(?<kind>[fiv])(?<index>[0-9]+)(?::(?<rect>[^\"]*))?\"", RegexOptions.CultureInvariant)]
    private static partial Regex Token();

    private string Name(Match match, Func<string, string> getUri)
    {
        int index = int.Parse(match.Groups["index"].ValueSpan, CultureInfo.InvariantCulture);
        string value;
        switch (match.Groups["kind"].Value)
        {
            case "f":
                value = getUri(Fonts.Fonts[index].PartName);
                break;
            case "i":
                value = getUri(Images.Renditions[index].PartName);
                break;
            default:
                XpsImageRendition image = Images.Renditions[index];
                string[] parts = match.Groups["rect"].Value.Split(',');
                value = string.Join(
                    ',',
                    XpsNumberFormat.Coordinate(Number(parts[0]) * image.NaturalWidth),
                    XpsNumberFormat.Coordinate(Number(parts[1]) * image.NaturalHeight),
                    XpsNumberFormat.Coordinate(Number(parts[2]) * image.NaturalWidth),
                    XpsNumberFormat.Coordinate(Number(parts[3]) * image.NaturalHeight));
                break;
        }

        return match.Groups["name"].Value + "=\"" + value + "\"";
    }

    private static double Number(string text)
    {
        return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
