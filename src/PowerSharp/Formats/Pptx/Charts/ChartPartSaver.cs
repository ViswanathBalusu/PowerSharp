// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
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
    /// <summary>Gets the saver for the charts of a page.</summary>
    /// <param name="relationships">The relationships of the page.</param>
    /// <param name="parts">The parts of the save.</param>
    /// <returns>The saver.</returns>
    public Page ForPage(RelationshipCollection relationships, ClonedParts parts)
    {
        return new Page(this, relationships, parts);
    }

    private void WritePart(PartName part, Stream output, Chart chart, RelationshipCollection own)
    {
        // The workbook is what the relationships of these types lead to; the reader has checked that it is there.
        string? workbook = chart.Data.SourceKind == ChartDataSourceKind.None
            ? null
            : own.FirstOrDefault(static relationship => ChartRelationshipTypes.Translate(relationship.Type) is ChartRelationshipTypes.Package or ChartRelationshipTypes.OleObject)?.Id;
        ChartPartWriter.Write(scope, part, output, chart, images(own), hyperlinks(own), workbook);
    }

    // The part of an extended chart has no writer yet.
    private void RequireWriter(Chart chart, string page)
    {
        if (chart.Kind == ChartKind.Classic)
        {
            return;
        }

        const string Message = "Writing a new or edited extended chart is not implemented yet (spec 16, S16.14). Nothing was written.";
        scope.Diagnostics.ReportAndThrow(
            new Diagnostic
            {
                Code = FormatErrorCodes.Write,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.Compatibility,
                Message = Message,
                Location = new DiagnosticLocation(PartName: page),
            },
            new FeatureNotSupportedException(FormatErrorCodes.Write, Message));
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
            if (read is not null && !ChartDirtyTracker.IsChanged(frame))
            {
                return map;
            }

            Chart chart = frame.Chart;
            owner.RequireWriter(chart, page.Source?.Value ?? string.Empty);
            if (read is not null
                && page.GetById(map?.Invoke(read) ?? read) is { TargetMode: TargetMode.Internal, ResolvedTarget: { } part } relationship
                && parts.Contains(part))
            {
                PartName own = owner.Sharing.MustSplit(part, frame) ? parts.Copy(part) : part;
                parts.Rewrite(owner.Xml, own, (output, relationships) => owner.WritePart(own, output, chart, relationships));
                return own == part ? map : Redirect(page.AddInternal(relationship.Type, own).Id);
            }

            PartName name = parts.AllocateNames([PartKind.Chart])[0];
            parts.Add(name, PartKind.Chart, (output, relationships) => owner.WritePart(name, output, chart, relationships));
            string id = page.AddInternal(ChartRelationshipTypes.Chart, name).Id;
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
