// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Reads a chart part (spec 16 sections 5.3 to 5.12), with the safe XML settings of chapter 06 (FR-CHM-905). A part that cannot be read gives an empty chart with <see cref="Chart.IsReadable"/> false and PS1601; the save
/// copies such a part as it is.
/// </summary>
internal static class ChartPartReader
{
    /// <summary>Reads the chart.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="parts">The part and its related parts.</param>
    /// <param name="resolver">What the relationships of the part lead to.</param>
    /// <param name="frame">The frame that gets the chart, which the images of the part count as used by.</param>
    /// <returns>The detached chart.</returns>
    public static Chart Read(PptxReadContext context, ChartPartSet parts, ChartPartResolver resolver, ChartFrame frame)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(resolver);
        var chart = new Chart(parts.Kind) { Parts = parts };
        bool isRead;
        bool isTooLarge = false;
        try
        {
            using PptxPartReader reader = context.OpenPart(parts.Chart);
            isRead = MoveToRoot(reader, parts.Kind);
            if (isRead)
            {
                var content = new ChartReadContext(context, reader, parts, resolver.CreateImageHost(parts, frame), resolver.CreateHyperlinkHost(parts), absentBoolean: !resolver.IsOffice2007(), rootNamespace: chart.Kind == ChartKind.Classic ? ChartExNamespaces.C : ChartExNamespaces.Cx);
                isRead = chart.Kind == ChartKind.Classic ? ChartSpaceReader.Read(content, chart) : ChartEx.ChartExSpaceMapper.Read(content, chart);
                ReadToEnd(reader);
                content.Recorder.Complete();
                chart.PreservedHolders = content.PreservedHolders;
                isTooLarge = content.IsLimitExceeded;
            }
        }
        catch (XmlException)
        {
            isRead = false;
        }

        if (isTooLarge || !isRead)
        {
            // Too many points have a diagnostic of their own (FR-CHM-900).
            if (!isTooLarge)
            {
                Report(context, parts, parts.Chart.Name.Value);
            }

            return new Chart(parts.Kind) { Parts = parts, IsReadable = false };
        }

        foreach (ChartPartMember member in parts.Members)
        {
            // The workbook has diagnostics of its own (section 5.13).
            if (member is { Part: null, Family: { } family } && family < ChartPartFamily.WorkbookXlsx)
            {
                Report(context, parts, member.Relationship.Id);
            }
        }

        chart.MarkLoaded();
        return chart;
    }

    private static bool MoveToRoot(PptxPartReader reader, ChartKind kind)
    {
        while (reader.NodeType != XmlNodeType.Element)
        {
            if (!reader.Read())
            {
                return false;
            }
        }

        return reader.LocalName == "chartSpace" && reader.NamespaceURI == (kind == ChartKind.Classic ? ChartExNamespaces.C : ChartExNamespaces.Cx);
    }

    // Damage behind the content counts as well.
    private static void ReadToEnd(PptxPartReader reader)
    {
        while (reader.Read())
        {
        }
    }

    private static void Report(PptxReadContext context, ChartPartSet parts, string key)
    {
        context.Scope.Diagnostics.Report(DiagnosticDescriptors.ChartPartMissing, new DiagnosticLocation(PartName: parts.Chart.Name.Value), deduplicationKey: "part:" + key);
    }
}
