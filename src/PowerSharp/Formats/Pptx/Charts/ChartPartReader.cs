// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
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
                var content = new ChartReadContext(context, reader, parts, resolver.CreateImageHost(parts, frame), resolver.CreateHyperlinkHost(parts), absentBoolean: ChartDefaults.AbsentBoolean(resolver.IsOffice2007()), rootNamespace: chart.Kind == ChartKind.Classic ? ChartExNamespaces.C : ChartExNamespaces.Cx);
                isRead = chart.Kind == ChartKind.Classic ? ChartSpaceReader.Read(content, chart) : ChartEx.ChartExSpaceMapper.Read(content, chart);
                ReadToEnd(reader);
                content.Recorder.Complete();
                chart.PreservedHolders = content.PreservedHolders;
                isTooLarge = content.IsLimitExceeded;
                if (isRead)
                {
                    ReadStyleParts(context, parts, resolver, frame, chart);
                    ReadThemeOverride(context, parts, chart);
                    ReadUserShapes(context, parts, resolver, frame, chart);
                }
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

    // A style part that cannot be read stays as it is in the file and has no model (SR-CHM-092).
    private static void ReadStyleParts(PptxReadContext context, ChartPartSet parts, ChartPartResolver resolver, ChartFrame frame, Chart chart)
    {
        var mapper = new ChartStylePartMapper((fragment, read) =>
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(fragment.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)), writable: false);
            using PptxPartReader reader = context.OpenStream(stream, parts.Chart.Name.Value);
            while (reader.NodeType != XmlNodeType.Element && reader.Read())
            {
            }

            var content = new ChartReadContext(context, reader, parts, resolver.CreateImageHost(parts, frame), resolver.CreateHyperlinkHost(parts), rootNamespace: ChartExNamespaces.C);
            object? result = read(content);
            content.Recorder.Complete();
            return result;
        });
        chart.LoadStyleParts(
            ReadPart(ChartPartFamily.ChartStyle, mapper.Read),
            ReadPart(ChartPartFamily.ChartColorStyle, bytes => ChartColorStylePartMapper.Read(bytes, mapper)));

        T? ReadPart<T>(ChartPartFamily family, Func<byte[], T?> map)
            where T : class
        {
            if (parts.Find(family)?.Part is not { } part)
            {
                return null;
            }

            T? model = null;
            try
            {
                using Stream source = part.OpenRead();
                using var bytes = new MemoryStream();
                source.CopyTo(bytes);
                model = map(bytes.ToArray());
            }
            catch (XmlException)
            {
                // Reported below.
            }

            if (model is null)
            {
                ChartDiagnostics.Report(context.Scope.Diagnostics, DiagnosticDescriptors.InvalidChartValue, part.Name.Value, "/", part.Name.Value);
            }

            return model;
        }
    }

    private static void ReadThemeOverride(PptxReadContext context, ChartPartSet parts, Chart chart)
    {
        if (parts.Find(ChartPartFamily.ThemeOverride)?.Part is { } part && ChartThemeOverrideMapper.Read(context, part) is { } themeOverride)
        {
            // What a save writes for the override as read: a save replaces the part only when it writes something else.
            chart.ThemeOverrideAsRead = ChartThemeOverrideMapper.Write(themeOverride, context.Scope, part.Name.Value);
            chart.LoadThemeOverride(themeOverride);
        }
    }

    private static void ReadUserShapes(PptxReadContext context, ChartPartSet parts, ChartPartResolver resolver, ChartFrame frame, Chart chart)
    {
        if (parts.Find(ChartPartFamily.ChartUserShapes)?.Part is not { } part)
        {
            return;
        }

        ChartUserShapes? Load()
        {
            ChartUserShapes? read = ChartDrawingReader.Read(context, part, resolver.CreateImageHost(parts, part, frame), resolver.CreateHyperlinkHost(parts, part));
            read?.LoadSource(Load);
            return read;
        }

        chart.LoadUserShapes(Load());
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
