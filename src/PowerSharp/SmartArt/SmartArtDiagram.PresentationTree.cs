// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.SmartArt;

/// <summary>The presentation points of the diagram: what its layout definition makes of its nodes (spec 18 section 6.3 and section 6.4).</summary>
public sealed partial class SmartArtDiagram
{
    private SmartArtDefinitions? _definitions;
    private bool _isPresentationStale;

    // Null for a diagram whose definitions nobody has set.
    internal SmartArtDefinitions? Definitions
    {
        get => _definitions;
        set
        {
            _definitions = value;
            Data.ForgetShownNodes();
        }
    }

    // The limits of the load, for what is built later.
    internal ResourceLimits Limits { get; set; } = ResourceLimits.Server;

    // Whether the presentation points are older than the nodes, the definition or the layout variables (spec 18 section 6.9).
    internal bool IsPresentationStale => _isPresentationStale;

    // The repair of a file took connections of the presentation points away. The next build, which a save makes, puts them in order and keeps the formatting of the points.
    internal void LoadBrokenPresentation()
    {
        _isPresentationStale = true;
    }

    /// <summary>Builds the presentation points from the layout definition and writes them into the data model, as one change.</summary>
    /// <param name="diagnostics">Receives what stopped the build (PS1808) or was wrong in the definition (PS1810, PS1811), or <see langword="null"/>.</param>
    /// <param name="location">The location for the diagnostics.</param>
    /// <param name="deduplicationKey">The key of the diagram for the diagnostics.</param>
    /// <param name="cancellationToken">Stops the build, which has changed nothing then.</param>
    /// <returns><see langword="false"/> when the points stay as they were: a limit was broken, or there is no readable definition or no document point.</returns>
    /// <exception cref="InvalidOperationException">The diagram is not part of a presentation, which gives new points their IDs.</exception>
    internal bool RebuildPresentation(
        DiagnosticsReporter? diagnostics = null, DiagnosticLocation? location = null, string deduplicationKey = "", CancellationToken cancellationToken = default)
    {
        if (Definitions?.Layout is not { } layout)
        {
            return false;
        }

        Presentation presentation = Presentation
            ?? throw new InvalidOperationException("The diagram is not part of a presentation, which gives new presentation points their IDs. Add its frame to a slide first.");
        PresentationBuild build = PresentationTreeBuilder.Build(Data, layout, Limits, cancellationToken: cancellationToken);
        if (diagnostics is not null)
        {
            build.Report(diagnostics, location ?? new DiagnosticLocation(), deduplicationKey);
        }

        if (build.Root is null)
        {
            return false;
        }

        using (ChangeBatch.Begin(this))
        {
            PresentationPointWriter.Write(Data, build.Instances, layout.UniqueId, presentation.Ids);
            if (_isPresentationStale)
            {
                ModelJournal.UnversionedFieldChanging(this, ref _isPresentationStale);
                _isPresentationStale = false;
            }
        }

        return true;
    }

    // The nodes that the layout shows as text. The build is that of the current state, which the data model keeps until it changes; without a readable
    // definition, or beyond a limit, the presentation points that there are tell it.
    internal HashSet<SmartArtPoint> BuildShownNodes()
    {
        var shown = new HashSet<SmartArtPoint>(ReferenceEqualityComparer.Instance);
        if (Definitions?.Layout is { } layout && PresentationTreeBuilder.Build(Data, layout, Limits) is { Root: not null } build)
        {
            foreach (PresentationInstance instance in build.Instances)
            {
                if (instance.Algorithm?.Type == AlgorithmType.Text)
                {
                    shown.UnionWith(instance.PresentationOf);
                }
            }
        }
        else
        {
            foreach (SmartArtConnection connection in Data.Connections)
            {
                if (connection.Type == ConnectionType.PresentationOf && connection.Source is { } source)
                {
                    _ = shown.Add(source);
                }
            }
        }

        return shown;
    }

    /// <summary>Sets <c>custT</c> where the layout shows the text of a node, so that it keeps the font size of the text (FR-SMA-064). The caller makes it part of its change.</summary>
    /// <param name="node">The data point of the node.</param>
    internal void KeepFontSize(SmartArtPoint node)
    {
        foreach (SmartArtPoint point in FindPresentationPoints(static shown => shown.Algorithm == AlgorithmType.Text, ShowingPoints))
        {
            if (point.PropertySet is { } set && set.CustomPlacement?.CustomText != true)
            {
                set.CustomPlacement = (set.CustomPlacement ?? new PointCustomPlacement()) with { CustomText = true };
            }
        }

        IEnumerable<SmartArtPoint> ShowingPoints()
        {
            return Data.GetConnectionsFrom(node.ModelId).Where(static connection => connection.Type == ConnectionType.PresentationOf)
                .Select(static connection => connection.Destination).OfType<SmartArtPoint>();
        }
    }

    /// <summary>Finds the presentation point that holds the picture of a node: the first one whose shape is a picture placeholder (FR-SMA-030).</summary>
    /// <param name="node">The data point of the node.</param>
    /// <returns>The point, or <see langword="null"/> when the layout has none for the node.</returns>
    internal SmartArtPoint? FindPicturePoint(SmartArtPoint node)
    {
        return FindPresentationPoints(static shown => shown.HoldsPicture, () => Data.GetPresentationPoints(node.ModelId)).FirstOrDefault();
    }

    // The points of a node whose layout node has a trait. A node that has none can be newer than the presentation points, which are built then.
    private List<SmartArtPoint> FindPresentationPoints(Func<(AlgorithmType? Algorithm, bool HoldsPicture, bool HidesGeometry), bool> trait, Func<IEnumerable<SmartArtPoint>> candidates)
    {
        if (Definitions?.Layout is not { } layout)
        {
            return [];
        }

        HashSet<string> names = NamesOf(layout.Root, trait);
        List<SmartArtPoint> found = Find();
        if (found.Count == 0 && names.Count > 0 && Presentation is not null && RebuildPresentation())
        {
            found = Find();
        }

        return found;

        List<SmartArtPoint> Find()
        {
            return [.. candidates().Where(point => point.PropertySet?.PresentationName is { } name && names.Contains(name))];
        }
    }

    internal static HashSet<string> NamesOf(LayoutNode root, Func<(AlgorithmType? Algorithm, bool HoldsPicture, bool HidesGeometry), bool> trait)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<(LayoutElement Element, LayoutNode Owner)>();
        pending.Push((root, root));
        while (pending.TryPop(out (LayoutElement Element, LayoutNode Owner) next))
        {
            (LayoutElement element, LayoutNode owner) = next;
            IReadOnlyList<LayoutElement> children = [];
            switch (element)
            {
                case LayoutNode node:
                    (owner, children) = (node, node.Children);
                    break;
                case ForEachElement loop:
                    children = loop.Children;
                    break;
                case ChooseElement choose:
                    children = [.. choose.Branches.SelectMany(static branch => branch.Children), .. choose.Else?.Children ?? []];
                    break;
                case AlgorithmElement algorithm when trait((algorithm.Type, false, false)):
                case ShapeElement shape when trait((null, shape.PicturePlaceholder, shape.HideGeometry)):
                    _ = names.Add(owner.Name);
                    break;
            }

            foreach (LayoutElement child in children)
            {
                pending.Push((child, owner));
            }
        }

        return names;
    }

    private void MarkPresentationStale()
    {
        if (!_isPresentationStale)
        {
            ModelJournal.UnversionedFieldChanging(this, ref _isPresentationStale);
            _isPresentationStale = true;
        }
    }
}
