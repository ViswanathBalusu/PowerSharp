// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the content of a page from bottom to top: master, layout, own shapes (FR-SCN-040 to FR-SCN-043, FR-SCN-045).</summary>
internal sealed class SlidePageComposer
{
    private readonly ShapeTreeWalker _walker;

    internal SlidePageComposer(ShapeTreeWalker walker)
    {
        _walker = walker;
    }

    /// <summary>Draws the content of a slide, layout or master page. The shapes of a page itself are drawn with its placeholders.</summary>
    internal void Compose(PageBuildState page)
    {
        SlideBase source = page.Request.Source;
        if (SlideWithNotesComposer.Find(page.Request) is { } below && page.Request.Slide is { } shown)
        {
            SlideWithNotesComposer.Compose(page, shown, below.Notes);
            return;
        }

        if (page.Request.Page is { Kind: ScenePageKind.NotesPage, SubPage: > 0 })
        {
            NotesContinuation.Compose(page, EmitInherited, _walker);
            return;
        }

        switch (source)
        {
            case Slide slide:
                ComposeInherited(slide, page);
                break;
            case SlideLayout layout:
                EmitInherited(MasterContentVisibility.Of(layout).ShowsMaster ? layout.Master : null, page);
                break;
            case NotesSlide notes:
                EmitInherited(notes.ShowMasterShapes ? page.Snapshot.Presentation.NotesMaster : null, page);
                break;
            case NotesMaster master when page.Request.Page.Kind == ScenePageKind.NotesPage:
                GeneratedNotesPage.Compose(master, page, EmitInherited, _walker);
                return;
            default:
                break;
        }

        _walker.Walk(source.Shapes.Shapes, page, skipPlaceholders: false);

        if (page.Request.Page.Kind == ScenePageKind.HandoutPage)
        {
            if (page.Request.HandoutComments is { } comments)
            {
                HandoutCommentPages.Emit(page, comments);
            }
            else
            {
                HandoutGrid.Emit(page);
            }
        }
    }

    /// <summary>Draws what a slide shows of its master and layout.</summary>
    internal void ComposeInherited(Slide slide, PageBuildState page)
    {
        if (slide.Layout?.Master is null)
        {
            page.ReportOnce(DiagnosticDescriptors.SceneSourceMissing, "layout");
        }

        var visibility = MasterContentVisibility.Of(slide);
        EmitInherited(visibility.ShowsMaster ? slide.Layout?.Master : null, page);
        EmitInherited(visibility.ShowsLayout ? slide.Layout : null, page);
    }

    // Repeated content is an artifact: it is not part of the reading order of the page.
    private void EmitInherited(SlideBase? source, PageBuildState page)
    {
        if (source is null || source.Shapes.Shapes.All(static shape => shape.Placeholder is not null))
        {
            return;
        }

        using BuilderScope artifact = page.Builder.Artifact(ArtifactKind.Layout);
        EmitShared(source, page);
    }

    /// <summary>Draws the shapes that look the same on every page from the sub-lists of the session, and the others in their place between them.</summary>
    private void EmitShared(SlideBase source, PageBuildState page)
    {
        SharedSubListCache cache = page.Request.Caches.SharedSubLists;
        SceneCacheKey? key = cache.GetKey(source, page);
        var run = new List<Shape>();
        int part = 0;
        foreach (Shape shape in source.Shapes.Shapes)
        {
            // Placeholders are not drawn, whatever they hold.
            if (shape.Placeholder is not null)
            {
                continue;
            }

            if (SharedSubListCache.IsShareable(shape) && page.Animation?.IsChanged(shape) != true)
            {
                run.Add(shape);
                continue;
            }

            DrawRun();
            Walk([shape], page);
        }

        DrawRun();

        void DrawRun()
        {
            if (run.Count > 0)
            {
                Shape[] shapes = [.. run];
                run.Clear();
                int number = part++;
                SharedSubList Build()
                {
                    return SubListReplayer.Build(shapes, page, Walk);
                }

                Func<SharedSubList> build = page.Request.Caches.Store is { } store ? () => store.GetList(key, source, number, page, Build) : Build;
                if (!SubListReplayer.TryReplay(cache.Get(key, page.Request.Output, number, build), page))
                {
                    Walk(shapes, page);
                }
            }
        }
    }

    private void Walk(IReadOnlyList<Shape> shapes, PageBuildState page)
    {
        _walker.Walk(shapes, page, skipPlaceholders: true);
    }
}
