// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Draws a graphic frame by the URI of its <c>a:graphicData</c> (FR-SCN-230 to 233): charts, SmartArt and tables go to the contributors of the
/// session, tables and charts without one, OLE objects, zooms and 3D models to the built-in parts, and what nobody draws takes the fallback chain.
/// </summary>
internal sealed class GraphicFrameDispatcher : IElementPart
{
    public void Emit(ElementContext element)
    {
        if (element.Shape is not GraphicFrame frame)
        {
            return;
        }

        SceneComponents components = element.Page.Components;
        SceneContributors contributors = element.Page.Options.Contributors;
        if (!GraphicDataUriTable.TryGetKind(frame.GraphicDataUri, out GraphicDataKind kind))
        {
            EmitUnknown(element, frame);
            return;
        }

        switch (kind)
        {
            case GraphicDataKind.Table:
                EmitReplaceable(element, frame, "table", contributors.Tables, components.Table);
                break;
            case GraphicDataKind.Chart or GraphicDataKind.ChartEx:
                EmitReplaceable(element, frame, "chart", contributors.Charts, components.Chart);
                break;
            case GraphicDataKind.SmartArt:
                EmitSmartArt(element, frame, contributors.SmartArt, components.SmartArt);
                break;
            case GraphicDataKind.Ole:
                EmitBuiltIn(element, frame, "OLE object", components.OleObject);
                break;
            case GraphicDataKind.Model3D:
                EmitModel(element, frame, contributors.Models3D, components.Model3D);
                break;
            case GraphicDataKind.SlideZoom or GraphicDataKind.SectionZoom or GraphicDataKind.SummaryZoom:
                EmitBuiltIn(element, frame, "zoom", components.Zoom);
                break;
            default:
                EmitBuiltIn(element, frame, "legacy diagram", null);
                break;
        }
    }

    private static void EmitContributed(ElementContext element, GraphicFrame frame, string kind, IGraphicFrameRenderer? renderer)
    {
        if (renderer is null)
        {
            ContributorIsolation.Report(element, kind, exception: null);
        }
        else if (ContributorIsolation.TryRender(element, kind, () => renderer.CanRender(frame), (context, builder) => renderer.Render(frame, context, builder), Effects(element)))
        {
            return;
        }

        _ = FrameFallbackChain.TryDraw(element);
    }

    // A contributor of the session replaces the built-in drawing of tables and charts.
    private static void EmitReplaceable(ElementContext element, GraphicFrame frame, string kind, IGraphicFrameRenderer? renderer, IElementPart? builtIn)
    {
        if (renderer is null && builtIn is not null)
        {
            builtIn.Emit(element);
        }
        else
        {
            EmitContributed(element, frame, kind, renderer);
        }
    }

    // As for tables; the built-in part also draws what a contributor does not.
    private static void EmitSmartArt(ElementContext element, GraphicFrame frame, IGraphicFrameRenderer? renderer, IElementPart? builtIn)
    {
        if (renderer is null
            || !ContributorIsolation.TryRender(element, "SmartArt", () => renderer.CanRender(frame), (context, builder) => renderer.Render(frame, context, builder), effects: null))
        {
            EmitBuiltIn(element, frame, "SmartArt", builtIn);
        }
    }

    private static void EmitModel(ElementContext element, GraphicFrame frame, IModel3DRenderer? renderer, IElementPart? builtIn)
    {
        if (renderer is not null
            && ContributorIsolation.TryRender(element, "3D model", () => renderer.CanRender(frame), (context, builder) => renderer.Render(frame, context, builder), effects: null))
        {
            return;
        }

        EmitBuiltIn(element, frame, "3D model", builtIn);
    }

    private static void EmitBuiltIn(ElementContext element, GraphicFrame frame, string kind, IElementPart? part)
    {
        if (part is not null)
        {
            part.Emit(element);
            return;
        }

        ContributorIsolation.Report(element, kind, exception: null);
        _ = FrameFallbackChain.TryDraw(element);
    }

    private static void EmitUnknown(ElementContext element, GraphicFrame frame)
    {
        if (element.Page.Components.Unknown is { } part)
        {
            part.Emit(element);
        }
        else if (!FrameFallbackChain.TryDraw(element))
        {
            element.Page.Snapshot.Reporter.Report(
                DiagnosticDescriptors.GraphicDataUnknown,
                new DiagnosticLocation(PageIndex: element.Page.Request.Page.Index),
                [new KeyValuePair<string, string>("uri", frame.GraphicDataUri)],
                deduplicationKey: "graphic data " + frame.GraphicDataUri,
                elementRef: element.Ref);
        }
    }

    // The effects of a table apply to the whole table, which its contributor cannot do (FR-SCN-184).
    private static Formatting.EffectProperties? Effects(ElementContext element)
    {
        return element.Shape is Table table ? table.GetEffectiveTableFormat().Effects.Value : null;
    }
}
