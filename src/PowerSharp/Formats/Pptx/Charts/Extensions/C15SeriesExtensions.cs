// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts.Extensions;

/// <summary>The extensions of Office 2013 for series and for the references in them (SR-CHM-082).</summary>
internal static class C15SeriesExtensions
{
    private const string Range = "c15:datalabelsRange";
    private const string Formula = "c15:f";
    private const string Cache = "c15:dlblRangeCache";
    private const string FullReference = "c15:fullRef";
    private const string FormulaReference = "c15:formulaRef";
    private const string Cells = "c15:sqref";

    private static readonly ChartSchema s_range = new(Formula, Cache);
    private static readonly ChartSchema s_reference = new(Cells);

    /// <summary>Gets the row of a series. The filtered titles and the exceptions of filtered categories are kept as they are.</summary>
    public static ChartExtension Series { get; } = new(
        ChartExtensionUris.Filtering,
        "c15",
        ChartExNamespaces.C15,
        ["ser"],
        new ChartSchema("c15:filteredSeriesTitle", "c15:filteredCategoryTitle", "c15:categoryFilterExceptions", Range),
        ReadSeries,
        WriteSeries);

    /// <summary>
    /// Gets the row of a reference. The ranges in it describe the cells of the file, so they are gone once the reference is edited; an unedited reference keeps them.
    /// PowerPoint 16.0 writes the formulas of filtered series only here, without <c>c:f</c>.
    /// </summary>
    public static ChartExtension References { get; } = new(
        ChartExtensionUris.Filtering,
        "c15",
        ChartExNamespaces.C15,
        ["strRef", "numRef", "multiLvlStrRef"],
        new ChartSchema(FullReference, "c15:levelRef", FormulaReference),
        ReadReference,
        WriteReference);

    /// <summary>Gets the formula that the extension of a reference has.</summary>
    /// <param name="reference">What was kept of the reference, or <see langword="null"/>.</param>
    /// <returns>The formula, or <see langword="null"/>.</returns>
    public static string? GetFormula(ChartElement? reference)
    {
        if (reference is not null)
        {
            foreach (KeptChartContent kept in ChartExtensionRegistry.GetKept(reference, ChartExtensionUris.Filtering))
            {
                if (kept.Text is { } formula)
                {
                    return formula;
                }
            }
        }

        return null;
    }

    private static bool ReadSeries(ChartReadContext content, ChartElement owner, KeptChartContent kept, string name)
    {
        // The range belongs to the labels, which come before the extensions; without labels it has no place in the model.
        if (name != Range || owner is not ChartSeries { DataLabels: { } labels })
        {
            return false;
        }

        var range = new ChartValues(ChartDimension.DataLabelRange);
        string formula = string.Empty;
        var cache = new StringCache(0, [[]]);
        content.ReadElement(range, child =>
        {
            switch (child)
            {
                case Formula:
                    formula = content.ReadString(range);
                    return true;
                case Cache:
                    cache = StringCacheReader.Read(content, range);
                    return true;
                default:
                    return false;
            }
        });
        range.LoadContent(DataSourceReader.OfTexts((formula, cache), ChartSourceElement.StringReference));
        labels.LoadValueFromCellsRange(range);
        return true;
    }

    private static void WriteSeries(ChartChildren children, ChartExtensionTarget target)
    {
        if (target.Owner is not ChartSeries { DataLabels.ValueFromCellsRange: { } range })
        {
            return;
        }

        ChartValueContent content = range.Content;
        ChartElement? kept = ReferenceEquals(content, range.ReadContent) ? range : null;
        children.Element(Range, range, s_range, own =>
        {
            own.Content(Formula, content.Formula ?? string.Empty);
            if (content.PointCount > 0 || own.WasRead(Cache))
            {
                CacheWriter.AddTexts(own, Cache, content, kept);
            }
        });
    }

    private static bool ReadReference(ChartReadContext content, ChartElement owner, KeptChartContent kept, string name)
    {
        if (name != FormulaReference)
        {
            return false;
        }

        content.ReadInto(kept, child =>
        {
            if (child != Cells)
            {
                return false;
            }

            kept.Text = content.ReadString(kept);
            return true;
        });
        return true;
    }

    private static void WriteReference(ChartChildren children, ChartExtensionTarget target)
    {
        if (target.Formula is { } formula)
        {
            children.Inline(FormulaReference, s_reference, own => own.Content(Cells, formula));
        }
    }
}
