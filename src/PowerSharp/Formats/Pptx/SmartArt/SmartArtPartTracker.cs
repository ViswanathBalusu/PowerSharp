// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// Decides for each part of the diagrams of a save whether it is copied or written (spec 18 section 6.9). A part whose content in the model is that of the file is copied byte for byte (FR-SMA-008, FR-SMA-206), also a
/// drawing that cannot be read. The data part of an edited or repaired diagram is written from the model (FR-SMA-406), and so is a drawing whose shapes were edited. When the edit made the drawing stale, or the drawing of
/// an edited diagram cannot be read, the layout service makes a new one; without the service the drawing is left out (PS1806). <see cref="SmartArtSavePolicy"/> can ask for something else.
/// </summary>
/// <param name="scope">The save.</param>
/// <param name="xml">The context that the parts are searched in.</param>
/// <param name="images">Makes the image host of the relationships of a part.</param>
/// <param name="hyperlinks">Makes the hyperlink host of the relationships of a part.</param>
internal sealed class SmartArtPartTracker(
    OperationScope scope,
    PptxReadContext xml,
    Func<RelationshipCollection, IBlipWriteHost> images,
    Func<RelationshipCollection, IHyperlinkWriteHost> hyperlinks)
{
    private int _omitted;

    /// <summary>Gets what is written as the drawing of an edited diagram.</summary>
    public SmartArtSavePolicy Policy { get; init; }

    /// <summary>Gets the service that lays diagrams out, or <see langword="null"/>.</summary>
    public ISmartArtLayoutService? Layout { get; init; }

    /// <summary>Gets a value indicating whether the save only tells which parts it would write. It must not change the model then.</summary>
    public bool IsPlan { get; init; }

    /// <summary>Gets a value indicating whether every part that can be read is written from the model, changed or not (<see cref="PptxSaveOptions.ForceRewrite"/>, FR-PPTX-067).</summary>
    public bool IsForced { get; init; }

    /// <summary>Gives the tracker for the diagrams of one page.</summary>
    /// <param name="relationships">The relationships of the page as it is written.</param>
    /// <param name="parts">The parts of the save.</param>
    /// <returns>The tracker of the page.</returns>
    public Page ForPage(RelationshipCollection relationships, ClonedParts parts)
    {
        return new Page(this, relationships, parts);
    }

    /// <summary>Tells whether a page has to be written because of its diagrams although nothing on it was edited: the theme has other fonts now, or no drawing is wanted.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    public bool HasOutdatedDrawing(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.Shapes.Descendants().OfType<SmartArtFrame>().Any(frame => Policy == SmartArtSavePolicy.Omit
            ? frame.Diagram.DrawingState != SmartArtDrawingState.Absent
            : frame.Diagram is { IsPlaceStale: true, DrawingState: SmartArtDrawingState.Stale });
    }

    /// <summary>Reports the drawings that the save left out, once for the save (FR-SMA-204).</summary>
    public void ReportOmittedDrawings()
    {
        if (_omitted > 0)
        {
            scope.Diagnostics.Report(
                DiagnosticDescriptors.StaleOrAbsentDrawingsOmitted,
                default,
                [new KeyValuePair<string, string>("count", _omitted.ToString(CultureInfo.InvariantCulture))]);
        }
    }

    /// <summary>Reports edits of a diagram that the save loses (PS1816).</summary>
    /// <param name="scope">The save.</param>
    /// <param name="partName">The page.</param>
    /// <param name="frame">The frame.</param>
    /// <param name="reason">Why they are lost.</param>
    internal static void ReportNotWritten(OperationScope scope, string partName, SmartArtFrame frame, string reason)
    {
        // A frame of a part that is no page of the deck has no ref.
        string? reference = ElementRef.TryOf(frame, out ElementRef? found) ? found.ToString() : null;
        string name = reference ?? string.Create(CultureInfo.InvariantCulture, $"{partName}#{frame.Id}");
        scope.Diagnostics.Report(
            DiagnosticDescriptors.DiagramEditNotWritten,
            new DiagnosticLocation(PartName: partName),
            [new KeyValuePair<string, string>("frame", name), new KeyValuePair<string, string>("reason", reason)],
            "PS1816:" + name,
            reference);
    }

    /// <summary>The diagrams of one page.</summary>
    internal sealed class Page(SmartArtPartTracker owner, RelationshipCollection page, ClonedParts parts)
    {
        private static readonly string s_drawingType = PptxPartTable.Get(PartKind.DiagramDrawing).RelationshipTypes[0];

        private readonly OperationScope _scope = owner.Scope;

        /// <summary>Writes the parts of a diagram that have to be written.</summary>
        /// <param name="frame">The frame.</param>
        /// <param name="home">The reader that has the frame, or <see langword="null"/> for a new one.</param>
        /// <param name="target">The writer of the page, which learns the relationships of a new diagram.</param>
        /// <param name="map">Gives the relationship of the page for one of the part that the frame was read from, or <see langword="null"/> when that is the page itself.</param>
        public void Write(SmartArtFrame frame, SmartArtFrameReader? home, SmartArtFrameReader target, Func<string, string?>? map)
        {
            ArgumentNullException.ThrowIfNull(frame);
            ArgumentNullException.ThrowIfNull(target);
            if (home?.GetLoaded(frame) is not { } loaded)
            {
                WriteNew(frame, target);
                return;
            }

            target.SetWritten(frame, null);
            SmartArtDiagram diagram = frame.Diagram;
            UpdatePoints(diagram);
            bool dataChanged = DataModelWriter.GetContentHash(diagram.Data, _scope.Limits) != loaded.ContentHash.Value;
            if (dataChanged && diagram.DrawingState == SmartArtDrawingState.Fresh)
            {
                // A drawing that nobody has read can turn out to be unreadable.
                _ = diagram.Drawing;
            }

            SmartArtDrawing? drawing = owner.IsForced && diagram.DrawingState == SmartArtDrawingState.Fresh ? diagram.Drawing : diagram.DrawingIfRead;
            bool drawingChanged = drawing is not null && !loaded.ShapeHashes.Value.SequenceEqual(DrawingPartWriter.GetShapeHashes(drawing, _scope.Limits));
            // Definitions that a change gave are written into their parts; the cached drawing no longer fits them.
            SmartArtDefinitions? definitions = diagram.Definitions;
            bool replaced = definitions is { IsLayoutReplaced: true } or { IsQuickStyleReplaced: true } or { IsColorsReplaced: true };
            // The drawing of an edited diagram, and any drawing that is not wanted.
            bool isOutdated = (dataChanged || replaced || diagram.IsPlaceStale) && diagram.DrawingState != SmartArtDrawingState.Fresh;
            bool isOmitted = owner.Policy == SmartArtSavePolicy.Omit
                ? isOutdated || loaded.DrawingId is not null
                : isOutdated && !(owner.Policy == SmartArtSavePolicy.KeepStale && diagram.DrawingState == SmartArtDrawingState.Stale);
            if (map is null && !dataChanged && !drawingChanged && !replaced && !isOmitted && !owner.IsForced)
            {
                return;
            }

            string dataId = Map(loaded.Ids.Data!);
            if (page.GetById(dataId) is not { TargetMode: TargetMode.Internal, ResolvedTarget: { } dataPart } || !parts.Contains(dataPart))
            {
                if (dataChanged || drawingChanged)
                {
                    ReportNotWritten(_scope, page.Source?.Value ?? string.Empty, frame, "its data part is not in the package any more");
                }

                return;
            }

            string? drawingId = loaded.DrawingId is { } readId ? Map(readId) : null;
            PartName? drawingPart = drawingId is not null && page.GetById(drawingId) is { } relationship && relationship.Type == s_drawingType && relationship.ResolvedTarget is { } found && parts.Contains(found)
                ? found
                : null;
            if (replaced || (owner.IsForced && definitions is not null))
            {
                WriteDefinitions(frame, definitions!, loaded, Map, target);
            }

            if (isOmitted)
            {
                bool wasRead = diagram.DrawingState != SmartArtDrawingState.Absent;
                if (Regenerate(diagram))
                {
                    if (drawingChanged)
                    {
                        ReportNotWritten(_scope, page.Source?.Value ?? string.Empty, frame, "the drawing whose shapes were edited is out of date and was made anew");
                    }

                    if (drawingId is not null && drawingPart is { } old && wasRead)
                    {
                        WriteDrawing(old, diagram.Drawing!, []);
                    }
                    else
                    {
                        // A part that cannot be read is not worth keeping.
                        RemoveDrawing(drawingId, drawingPart);
                        drawingId = new SmartArtFrameWriter(_scope, page, parts, owner.Images, owner.Hyperlinks).AddDrawing(diagram.Drawing!);
                    }

                    WriteData(dataPart, diagram, drawingId);
                    return;
                }

                owner._omitted++;
                if (drawingChanged)
                {
                    ReportNotWritten(_scope, page.Source?.Value ?? string.Empty, frame, "the drawing whose shapes were edited is out of date and was left out");
                }

                RemoveDrawing(drawingId, drawingPart);
                WriteData(dataPart, diagram, null);
                return;
            }

            if (drawingChanged)
            {
                if (drawingPart is { } part)
                {
                    WriteDrawing(part, drawing!, loaded.ShapeHashes.Value);
                }
                else
                {
                    ReportNotWritten(_scope, page.Source?.Value ?? string.Empty, frame, "its drawing part is not in the package any more");
                }
            }
            else if (owner.IsForced && drawing is not null && drawingPart is { } same)
            {
                WriteDrawing(same, drawing, loaded.ShapeHashes.Value);
            }

            string? link = drawingPart is null ? null : drawingId;
            if (dataChanged)
            {
                WriteData(dataPart, diagram, link);
            }
            else if (owner.IsForced)
            {
                // Nothing was edited, so the data part keeps a link that leads nowhere and gets none that it did not have.
                WriteData(dataPart, diagram, map is not null ? link : diagram.Data.DrawingLink is null ? null : drawingId);
            }
            else if (map is not null && link is not null && parts.GetDrawingLink(_scope, dataPart) is var named && named != link)
            {
                // The page calls the drawing by another name than the page that the frame comes from.
                if (named is null)
                {
                    WriteData(dataPart, diagram, link);
                }
                else
                {
                    parts.SetDrawingLink(_scope, dataPart, link);
                }
            }

            string Map(string id)
            {
                return map?.Invoke(id) ?? id;
            }
        }

        private void WriteNew(SmartArtFrame frame, SmartArtFrameReader target)
        {
            var writer = new SmartArtFrameWriter(_scope, page, parts, owner.Images, owner.Hyperlinks);
            SmartArtDiagram diagram = frame.Diagram;
            UpdatePoints(diagram);
            bool hasDrawing = diagram.DrawingState switch
            {
                SmartArtDrawingState.Fresh => owner.Policy != SmartArtSavePolicy.Omit,
                SmartArtDrawingState.Stale when owner.Policy == SmartArtSavePolicy.KeepStale => true,
                _ => Regenerate(diagram),
            };
            if (writer.TryWrite(diagram, hasDrawing ? diagram.Drawing : null, out DiagramRelationshipIds ids))
            {
                target.SetWritten(frame, ids);
                owner._omitted += hasDrawing ? 0 : 1;
            }
        }

        // FR-SMA-207, with and without the service.
        private void UpdatePoints(SmartArtDiagram diagram)
        {
            if (diagram.IsPresentationStale && !owner.IsPlan)
            {
                _ = diagram.RebuildPresentation(
                    _scope.Diagnostics, new DiagnosticLocation(PartName: page.Source?.Value), "presentation points of " + diagram.Parent?.DiagnosticName, _scope.Cancellation);
            }
        }

        // False when the drawing is not wanted, or nothing can make it.
        private bool Regenerate(SmartArtDiagram diagram)
        {
            if (owner.Policy != SmartArtSavePolicy.Regenerate || owner.Layout is not { } service || owner.IsPlan)
            {
                return false;
            }

            bool isDone = diagram.TryRefreshDrawing(service, out IReadOnlyList<Diagnostic> diagnostics, _scope.Cancellation);
            foreach (Diagnostic diagnostic in diagnostics)
            {
                _scope.Diagnostics.Report(diagnostic);
            }

            return isDone;
        }

        private void WriteDrawing(PartName part, SmartArtDrawing drawing, ImmutableArray<UInt128> read)
        {
            parts.Rewrite(
                owner.Xml,
                part,
                (output, own) => SmartArtFrameWriter.WritePart(_scope, part, output, writer => DrawingPartWriter.Write(writer, drawing, read, owner.Images(own), owner.Hyperlinks(own))));
        }

        private void WriteDefinitions(SmartArtFrame frame, SmartArtDefinitions definitions, LoadedDiagram loaded, Func<string, string> map, SmartArtFrameReader target)
        {
            string? newLayout = null, newQuickStyle = null, newColors = null;
            if ((owner.IsForced || definitions.IsLayoutReplaced) && definitions.Layout is { } layout)
            {
                newLayout = WriteDefinition(frame, PartKind.DiagramLayout, loaded.Parts.Layout, loaded.Ids.Layout, map, writer => LayoutDefinitionWriter.Write(writer, layout));
            }

            if ((owner.IsForced || definitions.IsQuickStyleReplaced) && definitions.QuickStyle is { } quickStyle)
            {
                newQuickStyle = WriteDefinition(frame, PartKind.DiagramQuickStyle, loaded.Parts.QuickStyle, loaded.Ids.QuickStyle, map, writer => QuickStyleDefinitionWriter.Write(writer, quickStyle));
            }

            if ((owner.IsForced || definitions.IsColorsReplaced) && definitions.Colors is { } colors)
            {
                newColors = WriteDefinition(frame, PartKind.DiagramColors, loaded.Parts.Colors, loaded.Ids.Colors, map, writer => ColorsDefinitionWriter.Write(writer, colors));
            }

            if ((newLayout ?? newQuickStyle ?? newColors) is not null)
            {
                target.SetWritten(frame, new DiagramRelationshipIds(null, newLayout, newQuickStyle, newColors));
            }
        }

        // Gives the relationship of the page to a part that the file does not have (FR-SMA-405), and null when the part of the file was written.
        private string? WriteDefinition(SmartArtFrame frame, PartKind kind, OpcPart? read, string? readId, Func<string, string> map, Action<PptxXmlWriter> write)
        {
            string type = PptxPartTable.Get(kind).RelationshipTypes[0];
            if (read is null)
            {
                if (readId is not null && page.GetById(readId) is { ResolvedTarget: { } dangling } old && old.Type == type && !parts.Contains(dangling))
                {
                    _ = page.Remove(readId);
                }

                PartName name = parts.AllocateNames([kind])[0];
                parts.Add(name, kind, (output, _) => SmartArtFrameWriter.WritePart(_scope, name, output, write));
                return page.AddInternal(type, name).Id;
            }

            string relationshipId = map(readId!);
            if (page.GetById(relationshipId) is not { TargetMode: TargetMode.Internal, ResolvedTarget: { } part } || !parts.Contains(part))
            {
                ReportNotWritten(_scope, page.Source?.Value ?? string.Empty, frame, "a definition part is not in the package any more");
                return null;
            }

            parts.Rewrite(owner.Xml, part, (output, _) => SmartArtFrameWriter.WritePart(_scope, part, output, write));
            return null;
        }

        // The page has no other diagram with this drawing: a frame that shares it has a copy (SR-SMA-006).
        private void RemoveDrawing(string? drawingId, PartName? drawingPart)
        {
            foreach (string id in page.Where(relationship => relationship.Type == s_drawingType && (relationship.Id == drawingId || (drawingPart is not null && relationship.ResolvedTarget == drawingPart)))
                .Select(static relationship => relationship.Id).ToArray())
            {
                _ = page.Remove(id);
            }
        }

        private void WriteData(PartName part, SmartArtDiagram diagram, string? drawingId)
        {
            SmartArtDrawingLink? link = drawingId is null ? null : new SmartArtDrawingLink(drawingId, diagram.Data.DrawingLink?.MinimumVersion ?? DataModelExtensions.MinimumVersion);
            parts.Rewrite(
                owner.Xml,
                part,
                (output, own) => SmartArtFrameWriter.WritePart(_scope, part, output, writer => DataModelWriter.Write(writer, diagram.Data, owner.Images(own), owner.Hyperlinks(own), link)));
        }
    }

    private OperationScope Scope => scope;

    private PptxReadContext Xml => xml;

    private Func<RelationshipCollection, IBlipWriteHost> Images => images;

    private Func<RelationshipCollection, IHyperlinkWriteHost> Hyperlinks => hyperlinks;
}
