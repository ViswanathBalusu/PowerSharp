// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Import.Pdf;

/// <summary>Collects the report of an import (spec 31 FR-IMP-006).</summary>
internal sealed class PdfReportBuilder
{
    private readonly List<ImportedUnitReport> _units = [];
    private readonly SortedDictionary<string, int> _counts = new(StringComparer.Ordinal);

    /// <summary>Gets the name of the unit of a page.</summary>
    /// <param name="index">The index of the page from 0.</param>
    /// <returns>The name.</returns>
    public static string GetUnit(int index)
    {
        return "page:" + (index + 1).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Lists shapes with those in groups.</summary>
    /// <param name="shapes">The shapes.</param>
    /// <returns>The groups and the shapes in them.</returns>
    public static IEnumerable<Shape> ListAll(IEnumerable<Shape> shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        var open = new Stack<Shape>(shapes.Reverse());
        while (open.TryPop(out Shape? shape))
        {
            yield return shape;
            if (shape is GroupShape group)
            {
                foreach (Shape member in group.Shapes.Reverse())
                {
                    open.Push(member);
                }
            }
        }
    }

    /// <summary>Adds the diagnostics of a unit and reports them.</summary>
    /// <param name="diagnostics">The diagnostics.</param>
    public void Add(ImportDiagnosticAggregator diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        foreach (KeyValuePair<string, int> count in diagnostics.Complete())
        {
            _counts[count.Key] = (int)Math.Min(int.MaxValue, _counts.GetValueOrDefault(count.Key) + (long)count.Value);
        }
    }

    /// <summary>Adds a page.</summary>
    /// <param name="slide">Its slide.</param>
    /// <param name="existing">The number of shapes that the slide had from its layout.</param>
    /// <param name="mode">The mode that was used.</param>
    /// <param name="diagnostics">The diagnostics of the page.</param>
    public void AddPage(Slide slide, int existing, ChosenMode mode, ImportDiagnosticAggregator diagnostics)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(diagnostics);
        int texts = 0;
        int pictures = 0;
        int tables = 0;
        int others = 0;
        foreach (Shape shape in ListAll(slide.Shapes.Shapes.Skip(existing)))
        {
            switch (shape)
            {
                case GroupShape:
                    break;
                case AutoShape { IsTextBox: true } or AutoShape { Placeholder: not null }:
                    texts++;
                    break;
                case PictureFrame:
                    pictures++;
                    break;
                case Table:
                    tables++;
                    break;
                default:
                    others++;
                    break;
            }
        }

        _units.Add(new ImportedUnitReport(
            diagnostics.Unit,
            ElementRef.Of(slide),
            ModeFallbacks.GetToken(mode.Mode),
            mode.FallbackReason,
            others,
            texts,
            pictures,
            tables,
            diagnostics.GetCount(DiagnosticDescriptors.PdfUnmappedGlyphs.Code),
            mode.Fidelity));
        Add(diagnostics);
    }

    /// <summary>Makes the report.</summary>
    /// <param name="fonts">The fonts that were replaced.</param>
    /// <param name="overridden">The permissions that were denied and overridden.</param>
    /// <returns>The report.</returns>
    public ImportReport Build(IReadOnlyList<FontSubstitution> fonts, IReadOnlyList<string> overridden)
    {
        return new ImportReport(ImportSourceKind.Pdf, _units, fonts, _counts) { OverriddenPermissions = overridden };
    }
}
