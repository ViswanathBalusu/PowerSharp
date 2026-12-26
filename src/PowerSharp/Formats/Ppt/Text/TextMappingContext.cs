// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>What the mappers of text formatting share during one load: the fonts, the colors and the reports.</summary>
internal sealed class TextMappingContext
{
    private readonly FontTable? _fonts;
    private readonly DiagnosticsReporter _reporter;
    private readonly Dictionary<int, TextFont?> _typefaces = [];
    private readonly Dictionary<int, TextFont?> _typefaces10 = [];

    /// <summary>Initializes the context.</summary>
    /// <param name="fonts">The font table of the document, or <see langword="null"/> when it has none.</param>
    /// <param name="reporter">The reporter of the load.</param>
    /// <param name="report">The load report, or <see langword="null"/>.</param>
    internal TextMappingContext(FontTable? fonts, DiagnosticsReporter reporter, PptLoadReportBuilder? report = null)
    {
        _fonts = fonts;
        _reporter = reporter;
        Report = report;
    }

    /// <summary>Gets the load report, or <see langword="null"/>.</summary>
    internal PptLoadReportBuilder? Report { get; }

    /// <summary>Gets or sets the text body that is being read, or <see langword="null"/> while styles are read.</summary>
    internal ModelNode? Body { get; set; }

    /// <summary>Reports a loss on the shape of <see cref="Body"/>.</summary>
    /// <param name="report">Reports the loss for the ref of the shape.</param>
    internal void ReportLater(Action<PptLoadReportBuilder, ElementRef?> report)
    {
        if (Body is { } body)
        {
            Report?.Later(body, report);
        }
        else if (Report is { } builder)
        {
            report(builder, null);
        }
    }

    /// <summary>Gets the reporter of the load.</summary>
    internal DiagnosticsReporter Reporter => _reporter;

    /// <summary>Gets or sets the offset of the record whose values are mapped, which locates the diagnostics.</summary>
    internal long Offset { get; set; }

    /// <summary>Gets the typeface of a font reference (FR-PPT-113).</summary>
    /// <param name="fontRef">The index in the font collection.</param>
    /// <returns>The typeface, one instance for each index, or <see langword="null"/> when the table has no such entry (0xFFFF means none).</returns>
    internal TextFont? GetTypeface(ushort fontRef)
    {
        if (_fonts is null || fontRef == ushort.MaxValue)
        {
            return null;
        }

        if (!_typefaces.TryGetValue(fontRef, out TextFont? font))
        {
            font = _fonts.GetTypeface(fontRef);
            _typefaces.Add(fontRef, font);
        }

        return font;
    }

    /// <summary>Gets the typeface of a font reference of the PP10 formatting, which has a collection of its own.</summary>
    /// <param name="fontRef">The index in the <c>FontCollection10Container</c>.</param>
    /// <returns>The typeface, one instance for each index, or <see langword="null"/> when there is no such entry.</returns>
    internal TextFont? GetTypeface10(ushort fontRef)
    {
        if (_fonts is null)
        {
            return null;
        }

        if (!_typefaces10.TryGetValue(fontRef, out TextFont? font))
        {
            font = _fonts.GetTypeface10(fontRef);
            _typefaces10.Add(fontRef, font);
        }

        return font;
    }

    /// <summary>Maps a color of text or of a bullet (SR-PPT-005, FR-PPT-099).</summary>
    /// <param name="color">The color.</param>
    /// <returns>The color, or <see langword="null"/> when it is not defined or its index is out of range (PS2221).</returns>
    internal ColorSpec? MapColor(ColorIndexStruct color)
    {
        if (color.Index == ColorIndexStruct.SRgb)
        {
            return ColorSpec.FromSrgb(color.Red, color.Green, color.Blue);
        }

        if (ColorSchemeMap.TryGetSchemeColor(color.Index, out SchemeColor slot))
        {
            return ColorSpec.FromScheme(slot);
        }

        if (color.Index != ColorIndexStruct.Undefined)
        {
            DocumentReports.Report(_reporter, DiagnosticDescriptors.SchemeColorIndexOutOfRange, Offset, "text color");
        }

        return null;
    }
}
