// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.SmartArt;
using Descriptors = PowerSharp.Diagnostics.DiagnosticDescriptors;

namespace PowerSharp.Rendering.SmartArt.TextFit;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>Tells how the text of every shape fits, in the order of the presentation tree (FR-SMA-197).</summary>
internal static class FitReportBuilder
{
    /// <summary>Builds the reports, and reports PS1813 for each shape whose text is still too large.</summary>
    /// <param name="root">The layout.</param>
    /// <param name="text">Tells which items show text.</param>
    /// <param name="diagnostics">Receives PS1813.</param>
    /// <param name="location">The place of the diagram.</param>
    internal static List<SmartArtFitReport> Build(LayoutBlock root, TextMeasurer text, DiagnosticsReporter diagnostics, DiagnosticLocation location)
    {
        var reports = new List<SmartArtFitReport>();
        foreach (LayoutBlock block in root.SelfAndDescendants())
        {
            if (block.PrimaryPt <= 0 || !block.Item.Instance.HasShape || !text.HasText(block.Item))
            {
                continue;
            }

            // A word that is broken has no height to tell, so the overflow is 0 there.
            double overflow = block.OverflowPt;
            double size = block.Item.Custom?.CustomText == true ? DeclaredSize(text.GetParagraphs(block.Item)) ?? block.PrimaryPt : block.PrimaryPt;
            reports.Add(new SmartArtFitReport(
                KeyOf(block.Item), block.Item.Name, (float)Math.Round(size, 2), overflow > 0, double.IsFinite(overflow) ? (float)Math.Round(overflow, 2) : 0));
            if (overflow > 0)
            {
                diagnostics.Report(Descriptors.NodeTextDoesNotFitAfter, location);
            }
        }

        return reports;
    }

    private static double? DeclaredSize(IReadOnlyList<ShownParagraph> paragraphs)
    {
        foreach (ShownParagraph paragraph in paragraphs)
        {
            if (paragraph.Source.Inlines is [var first, ..])
            {
                return first.Style.SizePt;
            }
        }

        return null;
    }

    internal static SmartArtNodeKey? KeyOf(LayoutItem item)
    {
        foreach (SmartArtPoint point in item.Instance.PresentationOf)
        {
            if (point.IsNode && point.Type != PointType.Document)
            {
                return point.Node.Key;
            }
        }

        return null;
    }
}
