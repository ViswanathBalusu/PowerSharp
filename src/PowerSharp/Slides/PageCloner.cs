// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Animation;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Formatting;
using PowerSharp.Themes;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>
/// Makes copies of layouts and masters within a presentation (spec 07 section 3.4, FR-DOM-053, FR-DOM-054). A copy is complete and detached, with page IDs and creation
/// IDs of its own; its shapes keep their IDs, which are unique on their page only.
/// </summary>
internal static class PageCloner
{
    /// <summary>Copies a layout. The copy has its page ID, and no master yet.</summary>
    internal static SlideLayout Clone(SlideLayout source)
    {
        Presentation presentation = source.HomePresentation;
        var copy = new SlideLayout(presentation) { CreationId = presentation.Ids.NewCreationId() };
        copy.SetLayoutTypeFromToken(source.LayoutTypeToken);
        copy.MatchingName = source.MatchingName;
        copy.Preserve = source.Preserve;
        copy.UserDrawn = source.UserDrawn;
        copy.ShowMasterShapes = source.ShowMasterShapes;
        copy.ShowMasterPlaceholderAnimations = source.ShowMasterPlaceholderAnimations;
        copy.HeaderFooter = source.HeaderFooter;
        copy.ColorMapOverride = source.ColorMapOverride?.Clone();
        copy.ThemeOverride = source.ThemeOverride is { } theme ? new ThemeOverride { Colors = theme.Colors?.Clone(), Fonts = theme.Fonts?.Clone(), Formats = theme.Formats?.Clone() } : null;
        CopyPage(source, copy, source.Guides, copy.Guides);
        presentation.PageIds.AssignNewId(copy);
        return copy;
    }

    /// <summary>Copies a master with its theme and all its layouts. The copy is not yet one of the masters.</summary>
    internal static SlideMaster Clone(SlideMaster source)
    {
        Presentation presentation = source.HomePresentation;
        var copy = new SlideMaster(presentation) { CreationId = presentation.Ids.NewCreationId() };
        copy.Preserve = source.Preserve;
        copy.HeaderFooter = source.HeaderFooter;
        copy.Theme = source.Theme.Clone();
        copy.ColorMap = source.ColorMap;
        var map = new TextCloneMap(id => MapRelationship(source, copy, id));
        copy.TextStyles.Title.CopyFrom(source.TextStyles.Title, map);
        copy.TextStyles.Body.CopyFrom(source.TextStyles.Body, map);
        copy.TextStyles.Other.CopyFrom(source.TextStyles.Other, map);
        TextCloning.CopyPreserved(source.TextStyles, copy.TextStyles, map);

        // The master takes the lower ID, as the files of PowerPoint have it.
        presentation.PageIds.AssignNewId(copy);
        foreach (SlideLayout layout in source.Layouts)
        {
            copy.Layouts.AttachLast(Clone(layout));
        }

        CopyPage(source, copy, source.Guides, copy.Guides);
        return copy;
    }

    private static void CopyPage(SlideBase source, SlideBase copy, DrawingGuideCollection guides, DrawingGuideCollection copyGuides)
    {
        Presentation presentation = source.HomePresentation;
        if (TimingOf(source) is { HasRoot: true })
        {
            throw new InvalidOperationException("Cannot copy " + source.DiagnosticName + ": copying a page with animations is not supported yet.");
        }

        copy.Name = source.Name;
        foreach (DrawingGuide guide in guides)
        {
            _ = copyGuides.AddLoaded(guide.Orientation, guide.Position, guide.Color, guide.Id, guide.Name, guide.UserDrawn);
        }

        if (source.BackgroundOrNull is { } background)
        {
            SlideBackground target = copy.Background;
            target.Properties = background.Properties;
            target.StyleReference = background.StyleReference;
            if (background.BlackWhiteModeToken is { } token)
            {
                target.SetBlackWhiteModeFromToken(token);
            }

            target.SetReadDetails(background.ReadDetails);
        }

        if (source.ExistingCustomData is { } data)
        {
            copy.CustomData.CopyFrom(data);
        }

        CopyShapes(source, copy);

        // The payloads of a page are anchored among its shapes, so they come after them.
        var map = new TextCloneMap(id => MapRelationship(source, copy, id));
        TextCloning.CopyPreserved(source, copy, map);
        PageAnimationMapper.Copy(source, copy);
        if (source.BackgroundOrNull is { } sourceBackground)
        {
            TextCloning.CopyPreserved(sourceBackground, copy.Background, map);
            _ = presentation.Images.CopyPreservedUsages(sourceBackground, copy.Background);
        }

        _ = presentation.Images.CopyPreservedUsages(source, copy);
        if (presentation.IsPreservedHolder(source))
        {
            presentation.RegisterPreservedHolder(copy);
        }

        foreach (IShapeCloneListener listener in presentation.ShapeCloneListeners)
        {
            listener.OnNodeCloned(source, copy);
            listener.OnCompleted();
        }
    }

    private static void CopyShapes(SlideBase source, SlideBase copy)
    {
        var connectors = new List<(Connector Source, Connector Copy)>();
        foreach (Shape shape in source.Shapes.Shapes)
        {
            var cloner = new ShapeCloner(source.HomePresentation, shape, copy.Shapes);
            List<Shape> originals = ShapeCollection.ListSubtrees([shape]);
            List<Shape> clones = ShapeCollection.ListSubtrees([cloner.Root]);
            for (int i = 0; i < originals.Count; i++)
            {
                // A copy of a whole page keeps what a copy of one shape onto a template changes.
                Shape original = originals[i];
                Shape clone = clones[i];
                clone.Placeholder = original.Placeholder;
                clone.IsUserDrawn = original.IsUserDrawn;
                clone.CreationId = original.CreationId;
                if (original.HasId)
                {
                    clone.SetIdFromFile(original.Id);
                }

                if (original is Connector connector)
                {
                    connectors.Add((connector, (Connector)clone));
                }
            }

            copy.Shapes.Shapes.Add(cloner.Root);
            cloner.CopyKeptState();
        }

        foreach ((Connector original, Connector clone) in connectors)
        {
            clone.SetEndsAsRead(original.Start, original.End);
        }
    }

    private static SlideTiming? TimingOf(SlideBase page)
    {
        return page is SlideLayout layout ? layout.Timing : (page as SlideMaster)?.Timing;
    }

    // What a part refers to by relationship is carried by whoever knows it, as when a shape moves to another page.
    private static string MapRelationship(SlideBase source, SlideBase copy, string id)
    {
        foreach (IShapeCloneListener listener in source.HomePresentation.ShapeCloneListeners)
        {
            if (listener.MapRelationship(source, copy, id) is { } mapped)
            {
                return mapped;
            }
        }

        throw new InvalidOperationException("Cannot copy " + source.DiagnosticName + ": it holds content bound to the relationship '" + id + "' of its part.");
    }
}
