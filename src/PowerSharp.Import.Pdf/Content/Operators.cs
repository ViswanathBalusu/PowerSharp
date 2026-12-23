// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Import.Pdf.Content;

/// <summary>The operators of content streams (ISO 32000-2 annex A). The comments give the names.</summary>
internal enum PdfOperator : byte
{
    /// <summary>Not an operator of the standard.</summary>
    Unknown = 0,

    /// <summary><c>b</c></summary>
    CloseFillStroke,

    /// <summary><c>B</c></summary>
    FillStroke,

    /// <summary><c>b*</c></summary>
    CloseFillStrokeEvenOdd,

    /// <summary><c>B*</c></summary>
    FillStrokeEvenOdd,

    /// <summary><c>BDC</c></summary>
    BeginMarkedContentWithProperties,

    /// <summary><c>BI</c>, with the image up to its <c>EI</c>.</summary>
    InlineImage,

    /// <summary><c>BMC</c></summary>
    BeginMarkedContent,

    /// <summary><c>BT</c></summary>
    BeginText,

    /// <summary><c>BX</c></summary>
    BeginCompatibility,

    /// <summary><c>c</c></summary>
    CurveTo,

    /// <summary><c>cm</c></summary>
    ConcatMatrix,

    /// <summary><c>CS</c></summary>
    SetStrokeSpace,

    /// <summary><c>cs</c></summary>
    SetFillSpace,

    /// <summary><c>d</c></summary>
    SetDash,

    /// <summary><c>d0</c></summary>
    SetGlyphWidth,

    /// <summary><c>d1</c></summary>
    SetGlyphWidthAndBounds,

    /// <summary><c>Do</c></summary>
    PaintXObject,

    /// <summary><c>DP</c></summary>
    MarkedPointWithProperties,

    /// <summary><c>EMC</c></summary>
    EndMarkedContent,

    /// <summary><c>ET</c></summary>
    EndText,

    /// <summary><c>EX</c></summary>
    EndCompatibility,

    /// <summary><c>f</c> and <c>F</c></summary>
    Fill,

    /// <summary><c>f*</c></summary>
    FillEvenOdd,

    /// <summary><c>G</c></summary>
    SetStrokeGray,

    /// <summary><c>g</c></summary>
    SetFillGray,

    /// <summary><c>gs</c></summary>
    SetExtendedState,

    /// <summary><c>h</c></summary>
    ClosePath,

    /// <summary><c>i</c></summary>
    SetFlatness,

    /// <summary><c>j</c></summary>
    SetLineJoin,

    /// <summary><c>J</c></summary>
    SetLineCap,

    /// <summary><c>K</c></summary>
    SetStrokeCmyk,

    /// <summary><c>k</c></summary>
    SetFillCmyk,

    /// <summary><c>l</c></summary>
    LineTo,

    /// <summary><c>m</c></summary>
    MoveTo,

    /// <summary><c>M</c></summary>
    SetMiterLimit,

    /// <summary><c>MP</c></summary>
    MarkedPoint,

    /// <summary><c>n</c></summary>
    EndPath,

    /// <summary><c>q</c></summary>
    Save,

    /// <summary><c>Q</c></summary>
    Restore,

    /// <summary><c>re</c></summary>
    Rectangle,

    /// <summary><c>RG</c></summary>
    SetStrokeRgb,

    /// <summary><c>rg</c></summary>
    SetFillRgb,

    /// <summary><c>ri</c></summary>
    SetRenderingIntent,

    /// <summary><c>s</c></summary>
    CloseStroke,

    /// <summary><c>S</c></summary>
    Stroke,

    /// <summary><c>SC</c></summary>
    SetStrokeColor,

    /// <summary><c>sc</c></summary>
    SetFillColor,

    /// <summary><c>SCN</c></summary>
    SetStrokeColorExtended,

    /// <summary><c>scn</c></summary>
    SetFillColorExtended,

    /// <summary><c>sh</c></summary>
    PaintShading,

    /// <summary><c>T*</c></summary>
    NextLine,

    /// <summary><c>Tc</c></summary>
    SetCharacterSpacing,

    /// <summary><c>Td</c></summary>
    MoveText,

    /// <summary><c>TD</c></summary>
    MoveTextSetLeading,

    /// <summary><c>Tf</c></summary>
    SetFont,

    /// <summary><c>Tj</c></summary>
    ShowText,

    /// <summary><c>TJ</c></summary>
    ShowTextAdjusted,

    /// <summary><c>TL</c></summary>
    SetLeading,

    /// <summary><c>Tm</c></summary>
    SetTextMatrix,

    /// <summary><c>Tr</c></summary>
    SetTextRendering,

    /// <summary><c>Ts</c></summary>
    SetTextRise,

    /// <summary><c>Tw</c></summary>
    SetWordSpacing,

    /// <summary><c>Tz</c></summary>
    SetHorizontalScaling,

    /// <summary><c>v</c></summary>
    CurveToFirstImplied,

    /// <summary><c>w</c></summary>
    SetLineWidth,

    /// <summary><c>W</c></summary>
    Clip,

    /// <summary><c>W*</c></summary>
    ClipEvenOdd,

    /// <summary><c>y</c></summary>
    CurveToSecondImplied,

    /// <summary><c>'</c></summary>
    NextLineShowText,

    /// <summary><c>"</c></summary>
    NextLineShowTextSpaced,
}

/// <summary>An operator and the operands it needs.</summary>
/// <param name="Operator">The operator.</param>
/// <param name="Name">Its name.</param>
/// <param name="Operands">
/// One letter for each operand: <c>n</c> a number, <c>N</c> a name, <c>s</c> a string, <c>a</c> an array, <c>p</c> a name or a dictionary. <c>+</c> is one or more
/// numbers, <c>*</c> any number of numbers and then a name or nothing, but not nothing at all.
/// </param>
internal sealed record PdfOperatorInfo(PdfOperator Operator, string Name, string Operands);

/// <summary>The table that the names of the operators are looked up in (spec 31 FR-IMP-120).</summary>
internal static class Operators
{
    // The longest name has three bytes.
    private const int MaxNameLength = 3;

    private static readonly PdfOperatorInfo[] s_all =
    [
        new(PdfOperator.CloseFillStroke, "b", ""),
        new(PdfOperator.FillStroke, "B", ""),
        new(PdfOperator.CloseFillStrokeEvenOdd, "b*", ""),
        new(PdfOperator.FillStrokeEvenOdd, "B*", ""),
        new(PdfOperator.BeginMarkedContentWithProperties, "BDC", "Np"),
        new(PdfOperator.InlineImage, "BI", ""),
        new(PdfOperator.BeginMarkedContent, "BMC", "N"),
        new(PdfOperator.BeginText, "BT", ""),
        new(PdfOperator.BeginCompatibility, "BX", ""),
        new(PdfOperator.CurveTo, "c", "nnnnnn"),
        new(PdfOperator.ConcatMatrix, "cm", "nnnnnn"),
        new(PdfOperator.SetStrokeSpace, "CS", "N"),
        new(PdfOperator.SetFillSpace, "cs", "N"),
        new(PdfOperator.SetDash, "d", "an"),
        new(PdfOperator.SetGlyphWidth, "d0", "nn"),
        new(PdfOperator.SetGlyphWidthAndBounds, "d1", "nnnnnn"),
        new(PdfOperator.PaintXObject, "Do", "N"),
        new(PdfOperator.MarkedPointWithProperties, "DP", "Np"),
        new(PdfOperator.EndMarkedContent, "EMC", ""),
        new(PdfOperator.EndText, "ET", ""),
        new(PdfOperator.EndCompatibility, "EX", ""),
        new(PdfOperator.Fill, "f", ""),
        new(PdfOperator.Fill, "F", ""),
        new(PdfOperator.FillEvenOdd, "f*", ""),
        new(PdfOperator.SetStrokeGray, "G", "n"),
        new(PdfOperator.SetFillGray, "g", "n"),
        new(PdfOperator.SetExtendedState, "gs", "N"),
        new(PdfOperator.ClosePath, "h", ""),
        new(PdfOperator.SetFlatness, "i", "n"),
        new(PdfOperator.SetLineJoin, "j", "n"),
        new(PdfOperator.SetLineCap, "J", "n"),
        new(PdfOperator.SetStrokeCmyk, "K", "nnnn"),
        new(PdfOperator.SetFillCmyk, "k", "nnnn"),
        new(PdfOperator.LineTo, "l", "nn"),
        new(PdfOperator.MoveTo, "m", "nn"),
        new(PdfOperator.SetMiterLimit, "M", "n"),
        new(PdfOperator.MarkedPoint, "MP", "N"),
        new(PdfOperator.EndPath, "n", ""),
        new(PdfOperator.Save, "q", ""),
        new(PdfOperator.Restore, "Q", ""),
        new(PdfOperator.Rectangle, "re", "nnnn"),
        new(PdfOperator.SetStrokeRgb, "RG", "nnn"),
        new(PdfOperator.SetFillRgb, "rg", "nnn"),
        new(PdfOperator.SetRenderingIntent, "ri", "N"),
        new(PdfOperator.CloseStroke, "s", ""),
        new(PdfOperator.Stroke, "S", ""),
        new(PdfOperator.SetStrokeColor, "SC", "+"),
        new(PdfOperator.SetFillColor, "sc", "+"),
        new(PdfOperator.SetStrokeColorExtended, "SCN", "*"),
        new(PdfOperator.SetFillColorExtended, "scn", "*"),
        new(PdfOperator.PaintShading, "sh", "N"),
        new(PdfOperator.NextLine, "T*", ""),
        new(PdfOperator.SetCharacterSpacing, "Tc", "n"),
        new(PdfOperator.MoveText, "Td", "nn"),
        new(PdfOperator.MoveTextSetLeading, "TD", "nn"),
        new(PdfOperator.SetFont, "Tf", "Nn"),
        new(PdfOperator.ShowText, "Tj", "s"),
        new(PdfOperator.ShowTextAdjusted, "TJ", "a"),
        new(PdfOperator.SetLeading, "TL", "n"),
        new(PdfOperator.SetTextMatrix, "Tm", "nnnnnn"),
        new(PdfOperator.SetTextRendering, "Tr", "n"),
        new(PdfOperator.SetTextRise, "Ts", "n"),
        new(PdfOperator.SetWordSpacing, "Tw", "n"),
        new(PdfOperator.SetHorizontalScaling, "Tz", "n"),
        new(PdfOperator.CurveToFirstImplied, "v", "nnnn"),
        new(PdfOperator.SetLineWidth, "w", "n"),
        new(PdfOperator.Clip, "W", ""),
        new(PdfOperator.ClipEvenOdd, "W*", ""),
        new(PdfOperator.CurveToSecondImplied, "y", "nnnn"),
        new(PdfOperator.NextLineShowText, "'", "s"),
        new(PdfOperator.NextLineShowTextSpaced, "\"", "nns"),
    ];

    private static readonly FrozenDictionary<int, PdfOperatorInfo> s_byName = MakeTable();

    /// <summary>Gets all operators.</summary>
    public static IReadOnlyList<PdfOperatorInfo> All => s_all;

    /// <summary>Finds an operator.</summary>
    /// <param name="name">The bytes of the keyword.</param>
    /// <returns>The operator, or <see langword="null"/> when the standard has none of that name.</returns>
    public static PdfOperatorInfo? Find(ReadOnlySpan<byte> name)
    {
        return name.Length is > 0 and <= MaxNameLength && s_byName.TryGetValue(Key(name), out PdfOperatorInfo? info) ? info : null;
    }

    private static int Key(ReadOnlySpan<byte> name)
    {
        int key = 0;
        foreach (byte part in name)
        {
            key = (key << 8) | part;
        }

        return key;
    }

    private static FrozenDictionary<int, PdfOperatorInfo> MakeTable()
    {
        var table = new Dictionary<int, PdfOperatorInfo>();
        foreach (PdfOperatorInfo info in s_all)
        {
            table.Add(Key(System.Text.Encoding.ASCII.GetBytes(info.Name)), info);
        }

        return table.ToFrozenDictionary();
    }
}
