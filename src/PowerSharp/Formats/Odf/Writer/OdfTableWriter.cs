// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// Writes a table as <c>table:table</c> (T23.09.04, FR-ODP-382, FR-ODP-409): columns, rows, cells, spans and covered cells, with the look of every cell in its own
/// automatic style, and the table style as a <c>table:table-template</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Place.</b> <see cref="Write"/> writes the element into the <c>draw:frame</c> that the caller has open. <see cref="WriteTemplates"/> writes the templates of
/// the tables written so far, with their cell styles, into <c>office:styles</c>, so the pages are written first, as <see cref="PageWriter"/> does it.
/// </para>
/// <para>
/// <b>Styles.</b> A cell style holds the effective format of the cell, so a program that knows no templates draws the table too. The standard has the borders, the
/// padding, the alignment and the color of the background in <c>style:table-cell-properties</c>. LibreOffice Impress reads them from the paragraph and the
/// graphic properties instead, so with <see cref="OdfExtensions.LibreOffice"/> they are written there as well.
/// </para>
/// <para>
/// <b>Losses.</b> A gradient is written as its first color (PS2343), a pattern as its foreground and a picture not at all (PS2325), a line with a dash or a compound
/// that a border does not have as the nearest one (PS2345), and diagonal borders not at all (PS2345).
/// </para>
/// </remarks>
internal sealed class OdfTableWriter
{
    // The thinnest line that has a width: half a point.
    private static readonly Length s_hairline = new(Length.EmuPerPoint / 2);

    // The parts of a template, in the order of the schema (ODF 1.4 part 3, table:table-template).
    private static readonly (string LocalName, TableRegion Region)[] s_parts =
    [
        ("first-row", TableRegion.FirstRow),
        ("last-row", TableRegion.LastRow),
        ("first-column", TableRegion.FirstColumn),
        ("last-column", TableRegion.LastColumn),
        ("body", TableRegion.WholeTable),
        ("even-rows", TableRegion.Band2Horizontal),
        ("odd-rows", TableRegion.Band1Horizontal),
        ("even-columns", TableRegion.Band2Vertical),
        ("odd-columns", TableRegion.Band1Vertical),
    ];

    private readonly AutomaticStyleTable _styles;
    private readonly OdfTextWriter _text;
    private readonly OdfThemeResolver _theme;
    private readonly OdpSaveOptions _options;
    private readonly OperationScope _scope;
    private readonly AutomaticStyleTable _templateStyles;
    private readonly Dictionary<TableStyle, Template> _templates = [];
    private readonly HashSet<string> _templateNames;

    /// <summary>Creates the writer of a part.</summary>
    /// <param name="styles">The automatic styles of the part.</param>
    /// <param name="text">The writer of the text of the cells.</param>
    /// <param name="theme">Resolves the colors and fonts of the theme.</param>
    /// <param name="options">The options of the save.</param>
    /// <param name="scope">The scope of the save.</param>
    /// <param name="templatePrefix">What the names of the cell styles of the templates begin with; the writers of one document need different ones.</param>
    /// <param name="templateNames">The names of templates that the document has already, shared by its writers, or <see langword="null"/> for a document with one writer.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfTableWriter(AutomaticStyleTable styles, OdfTextWriter text, OdfThemeResolver theme, OdpSaveOptions options, OperationScope scope, string templatePrefix = "table-", HashSet<string>? templateNames = null)
    {
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        _styles = styles;
        _text = text;
        _theme = theme;
        _options = options;
        _scope = scope;
        Losses = new OdfSaveLosses(scope);
        _templateStyles = new AutomaticStyleTable(templatePrefix);
        _templateNames = templateNames ?? new HashSet<string>(StringComparer.Ordinal);
    }

    /// <summary>Gets what receives the losses of the save: the diagnostics, unless the save is planned.</summary>
    internal OdfSaveLosses Losses { get; init; }

    private bool WritesLibreOffice => (_options.Extensions & OdfExtensions.LibreOffice) != 0;

    /// <summary>Writes a table as the content of the frame that is open.</summary>
    /// <param name="writer">The writer, in a <c>draw:frame</c>.</param>
    /// <param name="table">The table.</param>
    /// <param name="context">What the text of the cells is written against, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="table"/> is <see langword="null"/>.</exception>
    public void Write(XmlWriter writer, Table table, OdfTextContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(table);
        MasterPageWriter.Start(writer, OdfNamespace.Table, "table");
        if (table.Name is { Length: > 0 } name)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Table, "name", name);
        }

        if (TableStyleName(table) is { } styleName)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Table, "style-name", styleName);
        }

        WriteTemplateReference(writer, table);
        foreach (TableColumn column in table.Columns)
        {
            MasterPageWriter.Start(writer, OdfNamespace.Table, "table-column");
            WriteSize(writer, AutomaticStyleFamily.TableColumn, OdfPropertyGroup.TableColumn, "column-width", "use-optimal-column-width", column.Width);
            writer.WriteEndElement();
        }

        for (int r = 0; r < table.Rows.Count; r++)
        {
            _scope.Cancellation.ThrowIfCancellationRequested();
            MasterPageWriter.Start(writer, OdfNamespace.Table, "table-row");
            WriteSize(writer, AutomaticStyleFamily.TableRow, OdfPropertyGroup.TableRow, "row-height", "use-optimal-row-height", table.Rows[r].Height);
            for (int c = 0; c < table.Columns.Count; c++)
            {
                WriteCell(writer, table, r, c, context);
            }

            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    /// <summary>Writes the templates of the tables written so far and the cell styles that they refer to, as children of <c>office:styles</c>.</summary>
    /// <param name="writer">The writer, in <c>office:styles</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void WriteTemplates(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _templateStyles.Write(writer);
        var templates = new List<Template>(_templates.Values);
        templates.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
        foreach (Template template in templates)
        {
            MasterPageWriter.Start(writer, OdfNamespace.Table, "table-template");
            MasterPageWriter.Attribute(writer, OdfNamespace.Table, "name", template.Name);

            // Which of a row and a column wins in a corner. The schemas require the four.
            foreach (string corner in (string[])["first-row-start-column", "first-row-end-column", "last-row-start-column", "last-row-end-column"])
            {
                MasterPageWriter.Attribute(writer, OdfNamespace.Table, corner, "row");
            }

            foreach ((string localName, string cellStyle) in template.Parts)
            {
                MasterPageWriter.Start(writer, OdfNamespace.Table, localName);
                MasterPageWriter.Attribute(writer, OdfNamespace.Table, "style-name", cellStyle);
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }
    }

    private string? TableStyleName(Table table)
    {
        var properties = new List<AutomaticStyleProperty>();
        if (table.Options.RightToLeft)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Table, OdfNamespace.Style, "writing-mode", "rl-tb"));
        }

        if (SolidOf(table.GetEffectiveTableFormat().Background.Value) is { } background)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Table, OdfNamespace.Fo, "background-color", OdfColor.Format(_theme.ResolveColor(background)), OdfValueKind.Color));
        }

        return properties.Count == 0 ? null : _styles.GetName(AutomaticStyleFamily.Table, new AutomaticStyleSpec(null, properties));
    }

    private void WriteTemplateReference(XmlWriter writer, Table table)
    {
        TableStyle? style = TableStyleResolver.Resolve(table);
        if (style is not null && _options.TableStyles == TableStyleOutput.DirectOnly)
        {
            Losses.Report(DiagnosticDescriptors.TableStyleFlattened, "odf.table.style");
            return;
        }

        if (style is not null)
        {
            if (!_templates.TryGetValue(style, out Template? template))
            {
                template = CreateTemplate(table, style);
                _templates.Add(style, template);
            }

            MasterPageWriter.Attribute(writer, OdfNamespace.Table, "template-name", template.Name);
        }

        TableOptions options = table.Options;
        Flag("use-first-row-styles", options.FirstRow);
        Flag("use-last-row-styles", options.LastRow);
        Flag("use-first-column-styles", options.FirstColumn);
        Flag("use-last-column-styles", options.LastColumn);
        Flag("use-banding-rows-styles", options.BandedRows);
        Flag("use-banding-columns-styles", options.BandedColumns);

        void Flag(string localName, bool value)
        {
            if (value)
            {
                MasterPageWriter.Attribute(writer, OdfNamespace.Table, localName, "true");
            }
        }
    }

    // A part of a template is one cell style, so it has the lines around its cells and not those inside of the region.
    private Template CreateTemplate(Table table, TableStyle style)
    {
        string wanted = style.Name.Length > 0 ? style.Name : "Table";
        string name = wanted;
        for (int i = 2; !_templateNames.Add(name); i++)
        {
            name = wanted + " " + i.ToString(CultureInfo.InvariantCulture);
        }

        var parts = new List<(string, string)>();
        foreach ((string localName, TableRegion region) in s_parts)
        {
            if (region != TableRegion.WholeTable && style[region] is null)
            {
                continue;
            }

            EffectiveRegionFormat format = table.GetEffectiveRegionFormat(region);
            var properties = new List<AutomaticStyleProperty>();
            AddFill(properties, format.Fill.Value);
            AddBorders(
                properties,
                LineOf(format.Borders.InsideVertical ?? format.Borders.Left),
                LineOf(format.Borders.InsideVertical ?? format.Borders.Right),
                LineOf(format.Borders.InsideHorizontal ?? format.Borders.Top),
                LineOf(format.Borders.InsideHorizontal ?? format.Borders.Bottom));
            AddText(properties, format.Text);
            parts.Add((localName, _templateStyles.GetName(AutomaticStyleFamily.TableCell, new AutomaticStyleSpec(null, properties))!));
        }

        return new Template(name, parts);
    }

    private void WriteSize(XmlWriter writer, AutomaticStyleFamily family, OdfPropertyGroup group, string size, string optimal, Length value)
    {
        // A size of zero is not valid. A reader makes such a row or column as large as its text.
        bool isEmpty = value <= Length.Zero;
        string name = _styles.GetName(
            family,
            new AutomaticStyleSpec(
                null,
                isEmpty ? [new AutomaticStyleProperty(group, OdfNamespace.Style, optimal, "true", OdfValueKind.Boolean)] :
                [
                    new AutomaticStyleProperty(group, OdfNamespace.Style, size, OdfLength.Format(value), OdfValueKind.Length),
                    new AutomaticStyleProperty(group, OdfNamespace.Style, optimal, "false", OdfValueKind.Boolean),
                ]))!;
        MasterPageWriter.Attribute(writer, OdfNamespace.Table, "style-name", name);
    }

    private void WriteCell(XmlWriter writer, Table table, int row, int column, OdfTextContext? context)
    {
        TableCell cell = table[row, column];
        bool covered = cell.IsHorizontalContinuation || cell.IsVerticalContinuation;
        MasterPageWriter.Start(writer, OdfNamespace.Table, covered ? "covered-table-cell" : "table-cell");
        if (covered)
        {
            // The look of the area is that of its first cell. A text that the area hides is kept, so that it is there again when the cells are split.
            if (cell.TextBody is { } hidden && OdfShapeWriter.HasText(hidden))
            {
                _text.Write(writer, hidden, (context ?? OdfTextContext.Empty) with { Inherited = OdfInheritedText.Of(hidden) });
            }

            writer.WriteEndElement();
            return;
        }

        MasterPageWriter.Attribute(writer, OdfNamespace.Table, "style-name", CellStyleName(table, row, column));
        if (cell.ColumnSpan > 1)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Table, "number-columns-spanned", cell.ColumnSpan.ToString(CultureInfo.InvariantCulture));
        }

        if (cell.RowSpan > 1)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Table, "number-rows-spanned", cell.RowSpan.ToString(CultureInfo.InvariantCulture));
        }

        if (cell.TextBody is { } body)
        {
            OdfTextContext text = context ?? OdfTextContext.Empty;
            _text.Write(writer, body, text.Inherited.Count > 0 ? text : text with { Inherited = OdfInheritedText.Of(body) });
        }

        writer.WriteEndElement();
    }

    private string CellStyleName(Table table, int row, int column)
    {
        EffectiveCellFormat format = table.GetEffectiveCellFormat(row, column);
        TableRange area = table.GetMergeArea(row, column) ?? new TableRange(row, column, 1, 1);
        EffectiveCellFormat end = area.RowSpan == 1 && area.ColumnSpan == 1 ? format : table.GetEffectiveCellFormat(area.LastRow, area.LastColumn);
        var properties = new List<AutomaticStyleProperty>();
        AddFill(properties, format.Fill.Value);
        AddBorders(properties, format.BorderLeft.Value, end.BorderRight.Value, format.BorderTop.Value, end.BorderBottom.Value);
        if (format.BorderDiagonalDown.Value is not null || format.BorderDiagonalUp.Value is not null)
        {
            Losses.Report(DiagnosticDescriptors.LineApproximated2, "odf.table.diagonal");
        }

        AddBox(properties, "padding-left", format.MarginLeft.Value);
        AddBox(properties, "padding-right", format.MarginRight.Value);
        AddBox(properties, "padding-top", format.MarginTop.Value);
        AddBox(properties, "padding-bottom", format.MarginBottom.Value);
        string anchor = format.Anchor.Value switch
        {
            TextAnchor.Center => "middle",
            TextAnchor.Bottom => "bottom",
            _ => "top",
        };
        properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.TableCell, OdfNamespace.Style, "vertical-align", anchor));
        if (WritesLibreOffice)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "textarea-vertical-align", anchor));
        }

        switch (format.Vertical.Value)
        {
            case VerticalTextKind.Vertical:
                properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.TableCell, OdfNamespace.Style, "rotation-angle", "270"));
                break;
            case VerticalTextKind.Vertical270:
                properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.TableCell, OdfNamespace.Style, "rotation-angle", "90"));
                break;
            case VerticalTextKind.EastAsianVertical:
                properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.TableCell, OdfNamespace.Style, "writing-mode", "tb-rl"));
                break;
            case VerticalTextKind.MongolianVertical:
                properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.TableCell, OdfNamespace.Style, "writing-mode", "tb-lr"));
                break;
            default:
                break;
        }

        AddText(properties, format.Text);
        return _styles.GetName(AutomaticStyleFamily.TableCell, new AutomaticStyleSpec(null, properties))!;
    }

    private void AddBox(List<AutomaticStyleProperty> properties, string localName, Length value)
    {
        if (value < Length.Zero)
        {
            // Text cannot start outside of its cell in ODF.
            Losses.Report(DiagnosticDescriptors.TextFeatureApproximated, "text.inset");
            value = Length.Zero;
        }

        string text = OdfLength.Format(value);
        properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.TableCell, OdfNamespace.Fo, localName, text, OdfValueKind.Length));
        if (WritesLibreOffice)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Fo, localName, text, OdfValueKind.Length));
        }
    }

    private void AddFill(List<AutomaticStyleProperty> properties, Fill fill)
    {
        ColorSpec? color = SolidOf(fill);
        string? text = color is null ? null : OdfColor.Format(_theme.ResolveColor(color));
        properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.TableCell, OdfNamespace.Fo, "background-color", text ?? "transparent", OdfValueKind.Color));
        if (!WritesLibreOffice)
        {
            return;
        }

        properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill", text is null ? "none" : "solid"));
        if (text is not null)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill-color", text, OdfValueKind.Color));
            Ratio opacity = _theme.ResolveOpacity(color!);
            if (opacity != Ratio.One)
            {
                properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "opacity", OdfPercent.Format(opacity), OdfValueKind.Percent));
            }
        }
    }

    // The one color that stands for a fill.
    private ColorSpec? SolidOf(Fill fill)
    {
        switch (fill)
        {
            case SolidFill solid:
                return solid.Color;
            case GradientFill gradient when gradient.Stops.Count > 0:
                Losses.Report(DiagnosticDescriptors.GradientApproximatedOnSave, "odf.table.gradient");
                return gradient.Stops[0].Color;
            case PatternFill pattern:
                Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, "odf.table.fill");
                return pattern.Foreground;
            case PictureFill:
                Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, "odf.table.fill");
                return null;
            default:
                return null;
        }
    }

    private void AddBorders(List<AutomaticStyleProperty> properties, LineProperties? left, LineProperties? right, LineProperties? top, LineProperties? bottom)
    {
        Add("-left", left);
        Add("-right", right);
        Add("-top", top);
        Add("-bottom", bottom);

        void Add(string side, LineProperties? line)
        {
            string text = FormatBorder(line, out string? widths);
            Put(OdfPropertyGroup.TableCell);
            if (WritesLibreOffice)
            {
                Put(OdfPropertyGroup.Paragraph);
            }

            void Put(OdfPropertyGroup group)
            {
                properties.Add(new AutomaticStyleProperty(group, OdfNamespace.Fo, "border" + side, text));
                if (widths is not null)
                {
                    properties.Add(new AutomaticStyleProperty(group, OdfNamespace.Style, "border-line-width" + side, widths));
                }
            }
        }
    }

    private string FormatBorder(LineProperties? line, out string? widths)
    {
        widths = null;
        if (line?.Fill is not { } fill || SolidOf(fill) is not { } color)
        {
            return "none";
        }

        Length width = line.Width is { } given ? Length.Max(given, s_hairline) : LineDefaults.Width;
        string style;
        if (line.Compound is null or CompoundLine.Single)
        {
            style = StyleOf(line.Dash);
        }
        else
        {
            style = "double";
            string third = OdfLength.Format(new Length(width.Emu / 3));
            widths = third + " " + OdfLength.Format(new Length(width.Emu - (width.Emu / 3 * 2))) + " " + third;
            if (line.Compound != CompoundLine.Double)
            {
                Losses.Report(DiagnosticDescriptors.LineApproximated2, "odf.table.compound");
            }
        }

        return OdfLength.Format(width) + " " + style + " " + OdfColor.Format(_theme.ResolveColor(color));
    }

    // The names after "dashed" are those of LibreOffice; the standard has only the line styles of XSL.
    private string StyleOf(LineDash? dash)
    {
        PresetLineDash? preset = (dash as PresetDash)?.Value;
        string? exact = preset switch
        {
            PresetLineDash.SystemDot => "dotted",
            PresetLineDash.Dash => "dashed",
            PresetLineDash.SystemDash when WritesLibreOffice => "fine-dashed",
            PresetLineDash.DashDot when WritesLibreOffice => "dash-dot",
            PresetLineDash.LargeDashDotDot when WritesLibreOffice => "dash-dot-dot",
            PresetLineDash.Solid => "solid",
            _ => dash is null ? "solid" : null,
        };
        if (exact is not null)
        {
            return exact;
        }

        Losses.Report(DiagnosticDescriptors.LineApproximated2, "odf.table.dash");
        return preset == PresetLineDash.Dot ? "dotted" : "dashed";
    }

    private void AddText(List<AutomaticStyleProperty> properties, EffectiveTableTextStyle text)
    {
        if (text.Bold.Value is { } bold)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Text, OdfNamespace.Fo, "font-weight", bold ? "bold" : "normal"));
        }

        if (text.Italic.Value is { } italic)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Text, OdfNamespace.Fo, "font-style", italic ? "italic" : "normal"));
        }

        if (text.Color.Value is { } color)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Text, OdfNamespace.Fo, "color", OdfColor.Format(_theme.ResolveColor(color)), OdfValueKind.Color));
        }

        if (_theme.ResolveTypeface(text.Latin.Value) is { } typeface)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Text, OdfNamespace.Fo, "font-family", "'" + typeface.Replace("'", string.Empty, StringComparison.Ordinal) + "'"));
        }
    }

    private static LineProperties? LineOf(StyledLine? line)
    {
        return (line as DirectStyledLine)?.Line;
    }

    private sealed record Template(string Name, IReadOnlyList<(string LocalName, string CellStyle)> Parts);
}
