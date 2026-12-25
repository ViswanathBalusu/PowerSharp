// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Primitives.Blobs;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;
using PowerSharp.Transitions;

namespace PowerSharp;

/// <summary>
/// Makes copies of slides, notes slides, layouts and masters, within a presentation or into another one (spec 07 sections 3.4 and 6.7, FR-DOM-053, FR-DOM-054, FR-DOM-280, FR-DOM-283).
/// A copy is complete and detached, with page IDs and creation IDs of its own; its shapes keep their IDs, which are unique on their page only.
/// </summary>
/// <remarks>With a <see cref="ShapeImporter"/>, which every page of one import shares, the copy belongs to its target and holds nothing of the source.</remarks>
internal static class PageCloner
{
    /// <summary>Copies a layout. The copy has its page ID, and no master yet.</summary>
    /// <param name="source">The layout.</param>
    /// <param name="importer">The import into another presentation, or <see langword="null"/>.</param>
    /// <returns>The copy.</returns>
    internal static SlideLayout Clone(SlideLayout source, ShapeImporter? importer = null)
    {
        Presentation presentation = importer?.Target ?? source.HomePresentation;
        var copy = new SlideLayout(presentation) { CreationId = presentation.Ids.NewCreationId() };
        copy.SetLayoutTypeFromToken(source.LayoutTypeToken);
        copy.MatchingName = source.MatchingName;
        copy.Preserve = source.Preserve;
        copy.UserDrawn = source.UserDrawn;
        copy.ShowMasterShapes = source.ShowMasterShapes;
        copy.ShowMasterPlaceholderAnimations = source.ShowMasterPlaceholderAnimations;
        copy.HeaderFooter = source.HeaderFooter;
        copy.ColorMapOverride = source.ColorMapOverride?.Clone();
        copy.ThemeOverride = Clone(source.ThemeOverride);
        CopyGuides(source.Guides, copy.Guides);
        CopyPage(source, copy, importer);
        presentation.PageIds.AssignNewId(copy);
        return copy;
    }

    /// <summary>Copies a master with its theme and its layouts. The copy is not yet one of the masters.</summary>
    /// <param name="source">The master.</param>
    /// <param name="importer">The import into another presentation, or <see langword="null"/>.</param>
    /// <param name="withLayouts">Whether the copy gets a copy of every layout.</param>
    /// <returns>The copy.</returns>
    internal static SlideMaster Clone(SlideMaster source, ShapeImporter? importer = null, bool withLayouts = true)
    {
        Presentation presentation = importer?.Target ?? source.HomePresentation;
        var copy = new SlideMaster(presentation) { CreationId = presentation.Ids.NewCreationId() };
        copy.Preserve = source.Preserve;
        copy.HeaderFooter = source.HeaderFooter;
        copy.Theme = source.Theme.Clone();
        copy.ColorMap = importer is null ? source.ColorMap : source.ColorMap.Clone();
        TextCloneMap map = CreateMap(source, copy, importer);
        copy.TextStyles.Title.CopyFrom(source.TextStyles.Title, map);
        copy.TextStyles.Body.CopyFrom(source.TextStyles.Body, map);
        copy.TextStyles.Other.CopyFrom(source.TextStyles.Other, map);
        TextCloning.CopyPreserved(source.TextStyles, copy.TextStyles, map);

        // The master takes the lower ID, as the files of PowerPoint have it.
        presentation.PageIds.AssignNewId(copy);
        if (withLayouts)
        {
            foreach (SlideLayout layout in source.Layouts)
            {
                copy.Layouts.AttachLast(Clone(layout, importer));
            }
        }

        CopyGuides(source.Guides, copy.Guides);
        CopyPage(source, copy, importer);
        return copy;
    }

    /// <summary>Fills a new slide with the content of another one, except the notes and the comments.</summary>
    /// <param name="source">The slide.</param>
    /// <param name="copy">The empty slide, which has its layout already.</param>
    /// <param name="importer">The import into another presentation, or <see langword="null"/>.</param>
    internal static void Fill(Slide source, Slide copy, ShapeImporter? importer)
    {
        copy.Hidden = source.Hidden;
        copy.ShowMasterShapes = source.ShowMasterShapes;
        copy.ShowMasterPlaceholderAnimations = source.ShowMasterPlaceholderAnimations;
        copy.ColorMapOverride = source.ColorMapOverride?.Clone();
        copy.ThemeOverride = Clone(source.ThemeOverride);
        CopyPage(source, copy, importer);
        CopyControls(source, copy, importer);
    }

    /// <summary>Copies a notes slide. The copy has no slide yet.</summary>
    /// <param name="source">The notes slide.</param>
    /// <param name="importer">The import into another presentation, or <see langword="null"/>.</param>
    /// <returns>The copy.</returns>
    internal static NotesSlide Clone(NotesSlide source, ShapeImporter? importer = null)
    {
        Presentation presentation = importer?.Target ?? source.HomePresentation;
        var copy = new NotesSlide(presentation) { CreationId = presentation.Ids.NewCreationId() };
        copy.ShowMasterShapes = source.ShowMasterShapes;
        copy.ShowMasterPlaceholderAnimations = source.ShowMasterPlaceholderAnimations;
        copy.ColorMapOverride = source.ColorMapOverride?.Clone();
        copy.ThemeOverride = Clone(source.ThemeOverride);
        CopyPage(source, copy, importer);
        return copy;
    }

    /// <summary>Copies the notes master of another presentation with its theme. The copy is not yet the notes master.</summary>
    /// <param name="source">The notes master.</param>
    /// <param name="importer">The import.</param>
    /// <returns>The copy.</returns>
    internal static NotesMaster Clone(NotesMaster source, ShapeImporter importer)
    {
        var copy = new NotesMaster(importer.Target) { CreationId = importer.Target.Ids.NewCreationId() };
        copy.HeaderFooter = source.HeaderFooter;
        copy.Theme = source.Theme.Clone();
        copy.ColorMap = source.ColorMap.Clone();
        copy.NotesStyle.CopyFrom(source.NotesStyle, CreateMap(source, copy, importer));
        CopyGuides(source.Guides, copy.Guides);
        CopyPage(source, copy, importer);
        return copy;
    }

    private static ThemeOverride? Clone(ThemeOverride? source)
    {
        return source is null ? null : new ThemeOverride { Colors = source.Colors?.Clone(), Fonts = source.Fonts?.Clone(), Formats = source.Formats?.Clone() };
    }

    private static void CopyGuides(DrawingGuideCollection guides, DrawingGuideCollection copies)
    {
        foreach (DrawingGuide guide in guides)
        {
            _ = copies.AddLoaded(guide.Orientation, guide.Position, guide.Color, guide.Id, guide.Name, guide.UserDrawn);
        }
    }

    private static void CopyPage(SlideBase source, SlideBase copy, ShapeImporter? importer)
    {
        copy.Name = source.Name;
        if (source.BackgroundOrNull is { } background)
        {
            SlideBackground target = copy.Background;
            target.Properties = background.Properties is { } properties && importer is not null ? importer.Images.Map(properties) : background.Properties;
            target.StyleReference = background.StyleReference;
            if (background.BlackWhiteModeToken is { } token)
            {
                target.SetBlackWhiteModeFromToken(token);
            }

            // What the reader kept of a picture or an effect graph names images of the source.
            BackgroundReadDetails? details = background.ReadDetails;
            target.SetReadDetails(importer is null || details is { Fill.Blip: null, EffectGraph: null, Effects: null } ? details : null);
        }

        if (source.ExistingCustomData is { } data)
        {
            copy.CustomData.CopyFrom(data, importer is null ? null : importer.MapPart);
        }

        CopyShapes(source, copy, importer);

        // The payloads of a page are anchored among its shapes, so they come after them.
        TextCloneMap map = CreateMap(source, copy, importer);
        TextCloning.CopyPreserved(source, copy, map);
        PageAnimationMapper.Copy(source, copy);
        if (source.BackgroundOrNull is { } sourceBackground)
        {
            TextCloning.CopyPreserved(sourceBackground, copy.Background, map);
        }

        if (importer is not null)
        {
            ImportSounds(source, importer);
            importer.CopyPageState(source, copy);
            return;
        }

        Presentation presentation = source.HomePresentation;
        if (source.BackgroundOrNull is { } original)
        {
            _ = presentation.Images.CopyPreservedUsages(original, copy.Background);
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

    private static void CopyShapes(SlideBase source, SlideBase copy, ShapeImporter? importer)
    {
        var connectors = new List<(Connector Source, Connector Copy)>();
        foreach (Shape shape in source.Shapes.Shapes)
        {
            ShapeCloner cloner = importer is null ? new ShapeCloner(source.HomePresentation, shape, copy.Shapes) : new ShapeCloner(importer, shape, copy.Shapes);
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

    // A control that keeps its state in properties is written from its model; the element of any other control is kept as it was read, with its parts.
    private static void CopyControls(Slide source, Slide copy, ShapeImporter? importer)
    {
        if (source.ControlsOrNull is not { Count: > 0 } controls || controls.Any(static control => control.Persistence != ActiveXPersistence.PropertyBag))
        {
            return;
        }

        PreservedPayload? element = copy.PreservedOrNull?.FirstOrDefault(static payload => payload is { Kind: PreservedKind.Element, LocalName: PptxNames.Controls });
        if (element is not null)
        {
            _ = copy.Preserved.Remove(element);
        }

        foreach (ActiveXControl control in controls)
        {
            copy.Controls.Add(new ActiveXControl(control.Name, control.ClassId, control.Persistence, control.Frame, control.WrittenProperties)
            {
                Fallback = control.Fallback is { } fallback && importer is not null ? (PictureFill)importer.Images.Map(fallback) : control.Fallback,
            });
        }
    }

    // The markup of a timing and the state of a transition name audio by its content.
    internal static void ImportSounds(SlideBase source, ShapeImporter importer)
    {
        SlideTransition? transition = source switch
        {
            Slide slide => slide.Transition,
            SlideLayout layout => layout.Transition,
            SlideMaster master => master.Transition,
            _ => null,
        };
        if (transition?.Sound is StartTransitionSound sound)
        {
            _ = importer.Blobs.Import(sound.Audio);
        }

        if (PageAnimationMapper.TimingOf(source) is { } timing)
        {
            foreach (BlobId audio in TimingReader.SoundsOf(timing))
            {
                _ = importer.Blobs.Import(audio);
            }
        }
    }

    private static TextCloneMap CreateMap(SlideBase source, SlideBase copy, ShapeImporter? importer)
    {
        if (importer is null)
        {
            return new TextCloneMap(id => MapRelationship(source, copy, id));
        }

        importer.EnterPage(source);
        return new TextCloneMap(importer.MapRelationship, importer.MapTarget, image => importer.Images.Map(image), importer.MapPayload);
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
