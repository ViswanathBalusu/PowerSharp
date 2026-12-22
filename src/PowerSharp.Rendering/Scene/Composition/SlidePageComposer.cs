// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
        switch (source)
        {
            case Slide slide:
                if (slide.Layout?.Master is null)
                {
                    page.ReportOnce(DiagnosticDescriptors.SceneSourceMissing, "layout");
                }

                var visibility = MasterContentVisibility.Of(slide);
                EmitInherited(visibility.ShowsMaster ? slide.Layout?.Master : null, page);
                EmitInherited(visibility.ShowsLayout ? slide.Layout : null, page);
                break;
            case SlideLayout layout:
                EmitInherited(MasterContentVisibility.Of(layout).ShowsMaster ? layout.Master : null, page);
                break;
            default:
                break;
        }

        _walker.Walk(source.Shapes.Shapes, page, skipPlaceholders: false);
    }

    // Repeated content is an artifact: it is not part of the reading order of the page.
    private void EmitInherited(SlideBase? source, PageBuildState page)
    {
        if (source is null || source.Shapes.Shapes.All(static shape => shape.Placeholder is not null))
        {
            return;
        }

        using BuilderScope artifact = page.Builder.Artifact(ArtifactKind.Layout);
        _walker.Walk(source.Shapes.Shapes, page, skipPlaceholders: true);
    }
}
