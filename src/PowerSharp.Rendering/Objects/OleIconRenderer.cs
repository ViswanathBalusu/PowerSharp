// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Images;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering;

/// <summary>Draws the icons of OLE objects: a page with the label below it (T15.08.04, FR-MED-093, FR-MED-094). Without it, a new object has a page without a label.</summary>
/// <remarks>The icon is a PNG picture with 192 pixels per inch. The same request and fonts give the same bytes. The object is neither opened nor run.</remarks>
/// <example>
/// <code>presentation.OleIconRenderer = OleIconRenderer.Instance;
/// slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(bytes, "notes.txt"), bounds);</code>
/// </example>
public sealed class OleIconRenderer : IOleIconRenderer
{
    private const double PixelsPerPoint = 192d / 72;
    private const int MaxPixels = 2048;
    private const int MaxLines = 2;

    // The width of an average character of a sans-serif font, as a share of its size.
    private const double CharacterWidth = 0.55;
    private const double LineHeight = 1.2;

    private static readonly XNamespace s_svg = "http://www.w3.org/2000/svg";
    private static readonly Size2D s_usualSize = new(Length.FromPoints(76), Length.FromPoints(48));

    private readonly IFontProvider? _fonts;

    internal OleIconRenderer(IFontProvider? fonts)
    {
        _fonts = fonts;
    }

    /// <summary>Gets the renderer with the fonts of the system. It can be used by several threads.</summary>
    public static OleIconRenderer Instance { get; } = new(null);

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    public ReadOnlyMemory<byte> RenderIcon(OleIconRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        (double width, double height) = (request.Size?.Width.ToPoints() ?? 0, request.Size?.Height.ToPoints() ?? 0);
        if (width < 1 || height < 1)
        {
            (width, height) = (s_usualSize.Width.ToPoints(), s_usualSize.Height.ToPoints());
        }

        // The picture fills the frame, so it has the proportions of the frame.
        double scale = Math.Min(PixelsPerPoint, MaxPixels / Math.Max(width, height));
        string svg = Draw(request.Label, width, height);
        return SvgFallbackRenderer.Render(Encoding.UTF8.GetBytes(svg), Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)), _fonts, default);
    }

    /// <summary>Breaks a label into lines. What does not fit is replaced by an ellipsis in the middle, because the end of a file name says what it is.</summary>
    /// <param name="label">The label.</param>
    /// <param name="length">The most characters of a line.</param>
    /// <returns>At most two lines, none for an empty label.</returns>
    internal static IReadOnlyList<string> Break(string label, int length)
    {
        // Characters that XML does not have, line ends and halves of surrogate pairs are left out.
        List<string> characters = [];
        TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(label);
        while (elements.MoveNext())
        {
            string element = elements.GetTextElement();
            if (!element.Any(char.IsControl) && IsXml(element))
            {
                characters.Add(element);
            }
        }

        length = Math.Max(3, length);
        int most = length * MaxLines;
        if (characters.Count > most)
        {
            int end = (most - 1) / 2;
            characters = [.. characters.Take(most - 1 - end), "\u2026", .. characters.TakeLast(end)];
        }

        return [.. characters.Chunk(length).Select(static line => string.Concat(line).Trim()).Where(static line => line.Length > 0)];
    }

    private static bool IsXml(string text)
    {
        try
        {
            _ = XmlConvert.VerifyXmlChars(text);
            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    /// <summary>Draws the icon as an SVG image.</summary>
    /// <param name="label">The label.</param>
    /// <param name="width">The width in points.</param>
    /// <param name="height">The height in points.</param>
    /// <returns>The image.</returns>
    internal static string Draw(string label, double width, double height)
    {
        double size = Math.Clamp(height / 6, 1, 12);
        IReadOnlyList<string> lines = Break(label, (int)(width / (size * CharacterWidth)));
        double textHeight = lines.Count * size * LineHeight;
        double pageHeight = Math.Min((height - textHeight) * 0.9, width * 4 / 3);
        double pageWidth = pageHeight * 3 / 4;
        double left = (width - pageWidth) / 2;
        double top = (height - textHeight - pageHeight) / 2;
        double fold = pageWidth * 0.3;
        double right = left + pageWidth;
        string stroke = Text(Math.Max(0.5, pageWidth / 48));
        var svg = new XElement(
            s_svg + "svg",
            new XAttribute("viewBox", $"0 0 {Text(width)} {Text(height)}"),
            new XAttribute("width", Text(width)),
            new XAttribute("height", Text(height)),
            Path($"M{Text(left)} {Text(top)}H{Text(right - fold)}L{Text(right)} {Text(top + fold)}V{Text(top + pageHeight)}H{Text(left)}Z", "#eeeeee"),
            Path($"M{Text(right - fold)} {Text(top)}V{Text(top + fold)}H{Text(right)}Z", "#ffffff"));
        for (int i = 0; i < lines.Count; i++)
        {
            svg.Add(new XElement(
                s_svg + "text",
                new XAttribute("x", Text(width / 2)),
                new XAttribute("y", Text(height - textHeight + (((i * LineHeight) + 0.95) * size))),
                new XAttribute("font-family", "Segoe UI, Arial, sans-serif"),
                new XAttribute("font-size", Text(size)),
                new XAttribute("text-anchor", "middle"),
                new XAttribute("fill", "#000000"),
                lines[i]));
        }

        return svg.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);

        XElement Path(string data, string fill)
        {
            return new XElement(s_svg + "path", new XAttribute("d", data), new XAttribute("fill", fill), new XAttribute("stroke", "#606060"), new XAttribute("stroke-width", stroke), new XAttribute("stroke-linejoin", "round"));
        }
    }

    private static string Text(double value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
