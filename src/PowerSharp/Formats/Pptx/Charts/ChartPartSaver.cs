// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes the parts of new and changed charts while the pages of a save are written (SR-CHM-007, SR-CHM-136, FR-CHM-414). Every other chart part is copied as it is.</summary>
/// <param name="scope">The save.</param>
/// <param name="xml">Reads the parts of the save.</param>
/// <param name="images">Makes the image host of a part.</param>
/// <param name="hyperlinks">Makes the hyperlink host of a part.</param>
/// <param name="sharing">Finds the charts that share a part.</param>
internal sealed class ChartPartSaver(
    OperationScope scope,
    PptxReadContext xml,
    Func<RelationshipCollection, IBlipWriteHost> images,
    Func<RelationshipCollection, IHyperlinkWriteHost> hyperlinks,
    Lazy<ChartPartSharing> sharing)
{
    /// <summary>Gets a value indicating whether a new chart gets style parts (<c>ChartSaveOptions.WriteStyleParts</c>).</summary>
    public bool WriteStyleParts { get; init; } = true;

    /// <summary>Gets the saver for the charts of a page.</summary>
    /// <param name="relationships">The relationships of the page.</param>
    /// <param name="parts">The parts of the save.</param>
    /// <returns>The saver.</returns>
    public Page ForPage(RelationshipCollection relationships, ClonedParts parts)
    {
        return new Page(this, relationships, parts);
    }

    // An edit inside the theme override is not one of the chart's own elements, so it is found by writing the override again.
    private bool HasChangedTheme(ChartFrame frame)
    {
        return frame.ChartIfRead is { ThemeOverride: { IsEmpty: false } themeOverride } chart
            && !ChartThemeOverrideMapper.Write(themeOverride, scope, "chart").AsSpan().SequenceEqual(chart.ThemeOverrideAsRead);
    }

    private void WritePart(PartName part, Stream output, Chart chart, RelationshipCollection own, ClonedParts parts)
    {
        if (chart.Kind == ChartKind.Extended)
        {
            ChartStylePartSaver.Write(chart, own, parts, writeDefaults: false);
            ChartEx.ChartExStyleParts.AddMissing(own, parts, ChartAppearance.LayoutOf(chart));
        }
        else
        {
            ChartStylePartSaver.Write(chart, own, parts, WriteStyleParts);
        }

        ChartStylePartSaver.WriteThemeOverride(chart, own, parts, scope, part);
        string? workbook = ChartWorkbookSaver.Write(chart, own, parts, scope);
        ChartPartWriter.Write(scope, part, output, chart, images(own), hyperlinks(own), workbook);
    }

    /// <summary>Writes the charts of one page.</summary>
    internal sealed class Page(ChartPartSaver owner, RelationshipCollection page, ClonedParts parts)
    {
        /// <summary>Writes the part of a chart when it is new or changed.</summary>
        /// <param name="frame">The frame.</param>
        /// <param name="home">What read the frame, or <see langword="null"/> for a new one.</param>
        /// <param name="target">The readers of the write, whose writer names the part in the frame.</param>
        /// <param name="map">Gives the relationships of the page for those of the read, or <see langword="null"/> when they are the same.</param>
        /// <returns>The function to write the frame with.</returns>
        public Func<string, string?>? Write(ChartFrame frame, ChartFrameReader? home, ChartFrameReader target, Func<string, string?>? map)
        {
            ArgumentNullException.ThrowIfNull(frame);
            ArgumentNullException.ThrowIfNull(target);
            string? read = home?.GetParts(frame)?.RelationshipId;
            if (read is not null && !ChartDirtyTracker.IsChanged(frame) && !owner.HasChangedTheme(frame))
            {
                return map;
            }

            Chart chart = frame.Chart;
            if (read is not null
                && page.GetById(map?.Invoke(read) ?? read) is { TargetMode: TargetMode.Internal, ResolvedTarget: { } part } relationship
                && parts.Contains(part))
            {
                PartName own = owner.Sharing.MustSplit(part, frame) ? parts.Copy(part) : part;
                parts.Rewrite(owner.Xml, own, (output, relationships) => owner.WritePart(own, output, chart, relationships, parts));
                return own == part ? map : Redirect(page.AddInternal(relationship.Type, own).Id);
            }

            PartKind kind = chart.Kind == ChartKind.Extended ? PartKind.ChartEx : PartKind.Chart;
            PartName name = parts.AllocateNames([kind])[0];
            parts.Add(name, kind, (output, relationships) => owner.WritePart(name, output, chart, relationships, parts));
            string id = page.AddInternal(chart.Kind == ChartKind.Extended ? ChartRelationshipTypes.ChartEx : ChartRelationshipTypes.Chart, name).Id;
            if (read is null)
            {
                target.Writer!.SetWritten(frame, id);
                return map;
            }

            return Redirect(id);

            Func<string, string?> Redirect(string written)
            {
                return old => string.Equals(old, read, StringComparison.Ordinal) ? written : map is null ? old : map(old);
            }
        }
    }

    private PptxReadContext Xml => xml;

    private ChartPartSharing Sharing => sharing.Value;
}
