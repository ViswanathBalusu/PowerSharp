// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Codecs.Pict;

/// <summary>The text state of a picture and its output, through the font system that metafiles use.</summary>
internal sealed class PictText
{
    private const int DefaultSize = 12;
    private const int MacRomanCodePage = 10000;
    private const int GrayMode = 49;

    // Bold, italic and underlined; the faces after them are not drawn.
    private const int Bold = 1;
    private const int Italic = 2;
    private const int Underline = 4;
    private const int OtherStyles = 0x78;

    private readonly MetafileText? _text;
    private readonly Dictionary<int, string> _names = [];

    internal PictText(MetafileSession session)
    {
        _text = session.Fonts is { } fonts ? new MetafileText(new LogFontResolver(fonts)) : null;
    }

    /// <summary>Gets or sets the start of the baseline of the last text, from which the next one may be measured.</summary>
    internal Vector2 Position { get; set; }

    internal int Font { get; set; }

    internal int Face { get; set; }

    /// <summary>Gets or sets the transfer mode; the default draws the letters only.</summary>
    internal int Mode { get; set; } = 1;

    internal int Size { get; set; }

    internal float SpaceExtra { get; set; }

    /// <summary>Gets or sets the space that is added to every character, as a part of the font size.</summary>
    internal float CharacterExtra { get; set; }

    internal Vector2 Ratio { get; set; } = Vector2.One;

    /// <summary>Sets the name of a font number of the picture and selects it.</summary>
    internal void SetName(int number, ReadOnlySpan<byte> name)
    {
        _names[number] = Decode(name);
        Font = number;
    }

    internal void Draw(PictPainter painter, ReadOnlySpan<byte> bytes)
    {
        if (_text is null || bytes.IsEmpty)
        {
            return;
        }

        string family = _names.TryGetValue(Font, out string? name) ? name : NameOf(Font);
        bool isSymbol = family.Equals("Symbol", StringComparison.OrdinalIgnoreCase);
        var request = new LogFont
        {
            Face = family,
            Weight = (Face & Bold) != 0 ? 700 : 400,
            Italic = (Face & Italic) != 0,
            Underline = (Face & Underline) != 0,
            Charset = isSymbol ? CharsetEncoding.Symbol : (byte)0,
        };
        float em = (Size > 0 ? Size : DefaultSize) * Ratio.Y;
        float stretch = Ratio.X / Ratio.Y;
        if (!(em > 0 && stretch > 0) || !float.IsFinite(em) || !float.IsFinite(stretch) || _text.Fonts.Resolve(request) is not { } font)
        {
            return;
        }

        if ((Face & OtherStyles) != 0)
        {
            painter.Canvas.Session.Approximated("outlined, shadowed, condensed or extended text");
        }

        string text = isSymbol ? Encoding.Latin1.GetString(bytes) : Decode(bytes);
        List<TextPiece> pieces = _text.LayoutText(font, request, text, false, em, stretch, null, null, CharacterExtra * em * stretch, SpaceExtra * Ratio.X);
        float width = 0f;
        foreach (TextPiece piece in pieces)
        {
            width += piece.Width * stretch;
        }

        int operation = Mode < 8 ? Mode & 3 : 1;
        if (Mode is >= 4 and not (GrayMode or PictPainter.TransparentMode))
        {
            painter.Canvas.Session.Approximated("transfer mode");
        }

        SolidPaint paint = MetafileCanvas.Solid(operation switch { 2 => 0xFFFFFF, 3 => painter.Background, _ => painter.Foreground });
        Vector2 position = Position;
        painter.Draw(operation == 2, () =>
        {
            MetafileCanvas canvas = painter.Canvas;
            using BuilderScope scope = canvas.Builder.Transform(Matrix3x2.CreateTranslation(position));
            float unit = em / font.Face.UnitsPerEm;
            if (operation == 0)
            {
                RectangleF box = new(0, -font.Face.Metrics.WinAscent * unit, width, (font.Face.Metrics.WinAscent + font.Face.Metrics.WinDescent) * unit);
                canvas.Fill(ClipRegion.BuildPath([box]), FillRule.NonZero, MetafileCanvas.Solid(painter.Background));
            }

            MetafileText.DrawPieces(canvas, pieces, em, stretch, Vector2.Zero, paint);
            List<RectangleF> lines = MetafileText.DecorationLines(request, font.Face.Metrics, unit, 0f, 0f, width);
            if (lines.Count > 0)
            {
                canvas.Fill(ClipRegion.BuildPath([.. lines]), FillRule.NonZero, paint);
            }
        });
    }

    // The code page is part of the shared framework.
    private static string Decode(ReadOnlySpan<byte> bytes)
    {
        return (CodePagesEncodingProvider.Instance.GetEncoding(MacRomanCodePage) ?? Encoding.Latin1).GetString(bytes);
    }

    // The numbers that Inside Macintosh gives to the fonts of the system.
    private static string NameOf(int number)
    {
        return number switch
        {
            0 => "Chicago",
            1 or 3 => "Geneva",
            2 => "New York",
            4 => "Monaco",
            20 => "Times",
            21 => "Helvetica",
            22 => "Courier",
            23 => "Symbol",
            _ => "",
        };
    }
}
