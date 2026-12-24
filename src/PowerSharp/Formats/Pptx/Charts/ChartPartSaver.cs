// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    private readonly Dictionary<ChartFrame, DrawingChanges?> _drawings = new(ReferenceEqualityComparer.Instance);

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

    private bool IsChanged(ChartFrame frame, ChartFrameReader? home)
    {
        return HasChangedChart(frame) || FindDrawingChanges(frame, home) is not null;
    }

    private bool HasChangedChart(ChartFrame frame)
    {
        return ChartDirtyTracker.IsChanged(frame) || HasChangedTheme(frame);
    }

    // The user shapes are in a part of their own, which also changes with the size of the frame. They are compared once in a save.
    private DrawingChanges? FindDrawingChanges(ChartFrame frame, ChartFrameReader? home)
    {
        if (!_drawings.TryGetValue(frame, out DrawingChanges? found))
        {
            if (frame.ChartIfRead is { UserShapes: { Source: { } source } shapes })
            {
                ChartDrawingChanges changes = source.FindChanges(shapes);
                bool isResized = changes.Shapes.Length > 0 && home?.GetReadSize(frame) is { } size && size != shapes.FrameSize;
                found = changes.IsChanged || isResized ? new DrawingChanges(shapes, changes, isResized) : null;
            }

            _drawings.Add(frame, found);
        }

        return found;
    }

    private void WriteDrawing(PartName part, DrawingChanges drawing, ClonedParts parts)
    {
        parts.Rewrite(xml, part, (output, own) => ChartDrawingWriter.Write(output, drawing.Shapes, drawing.Changes, drawing.IsResized, scope, part, images(own), hyperlinks(own)));
    }

    // Gives the relationship to a drawing part that is new, or null when the chart has the one of the file or none. Two charts can show one drawing part (SR-CHM-007).
    private string? WriteDrawing(ChartFrame frame, ChartFrameReader? home, RelationshipCollection own, ClonedParts parts)
    {
        if (FindDrawingChanges(frame, home) is not { } drawing)
        {
            return null;
        }

        if (drawing.Shapes.Source!.IsNew)
        {
            PartName name = parts.AllocateNames([PartKind.ChartUserShapes])[0];
            parts.Add(name, PartKind.ChartUserShapes, (output, relationships) => ChartDrawingWriter.Write(output, drawing.Shapes, drawing.Changes, isResized: false, scope, name, images(relationships), hyperlinks(relationships)));
            return own.AddInternal(ChartRelationshipTypes.ChartUserShapes, name).Id;
        }

        if (own.FirstOrDefault(static relationship => ChartRelationshipTypes.Translate(relationship.Type) == ChartRelationshipTypes.ChartUserShapes) is not { TargetMode: TargetMode.Internal, ResolvedTarget: { } part } relationship
            || !parts.Contains(part))
        {
            return null;
        }

        if (Sharing.MustSplit(part, frame, IsChanged))
        {
            part = parts.Copy(part);
            _ = own.Remove(relationship.Id);
            _ = own.AddInternal(relationship.Type, part, relationship.Id);
        }

        WriteDrawing(part, drawing, parts);
        return null;
    }

    private void WritePart(PartName part, Stream output, ChartFrame frame, ChartFrameReader? home, RelationshipCollection own, ClonedParts parts)
    {
        Chart chart = frame.Chart;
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
        string? newDrawing = WriteDrawing(frame, home, own, parts);
        ChartPartWriter.Write(scope, part, output, chart, images(own), hyperlinks(own), workbook, newDrawingRelationship: newDrawing);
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
            if (read is not null && !owner.IsChanged(frame, home))
            {
                return map;
            }

            Chart chart = frame.Chart;
            if (read is not null
                && page.GetById(map?.Invoke(read) ?? read) is { TargetMode: TargetMode.Internal, ResolvedTarget: { } part } relationship
                && parts.Contains(part))
            {
                PartName own = owner.Sharing.MustSplit(part, frame, owner.IsChanged) ? parts.Copy(part) : part;
                if (own == part && home!.GetParts(frame) is { } parsed && parsed.Chart.Name == part && !owner.HasChangedChart(frame)
                    && parsed.Find(ChartPartFamily.ChartUserShapes)?.Part?.Name is { } drawing && parts.Contains(drawing) && !owner.Sharing.MustSplit(drawing, frame, owner.IsChanged))
                {
                    // Only the drawing changed, so the part of the chart stays as it is.
                    owner.WriteDrawing(drawing, owner.FindDrawingChanges(frame, home)!, parts);
                    return map;
                }

                parts.Rewrite(owner.Xml, own, (output, relationships) => owner.WritePart(own, output, frame, home, relationships, parts));
                return own == part ? map : Redirect(page.AddInternal(relationship.Type, own).Id);
            }

            PartKind kind = chart.Kind == ChartKind.Extended ? PartKind.ChartEx : PartKind.Chart;
            PartName name = parts.AllocateNames([kind])[0];
            parts.Add(name, kind, (output, relationships) => owner.WritePart(name, output, frame, home, relationships, parts));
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

    // What a save writes into the drawing part of a chart.
    private sealed record DrawingChanges(ChartUserShapes Shapes, ChartDrawingChanges Changes, bool IsResized);

    private PptxReadContext Xml => xml;

    private ChartPartSharing Sharing => sharing.Value;
}
