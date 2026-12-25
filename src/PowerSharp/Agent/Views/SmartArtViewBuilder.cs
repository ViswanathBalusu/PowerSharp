// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The SmartArt fields of a DeckView (spec 18 section 12.1): a <c>smartArt</c> object and the node tree <c>nodes</c> on the frame. Node text,
/// layout titles and IDs that come from the file are written as data only (FR-SMA-303).
/// </summary>
internal static class SmartArtViewBuilder
{
    internal static IDeckViewContributor[] All { get; } = [new FrameContributor(), new NodeContributor()];

    private const int MaxTraceEntries = 60;

    private static bool IsVisibleIn(SmartArtNode node, DeckViewNodeBuilder builder)
    {
        return builder.Options.IncludeHidden || builder.Detail == DetailLevel.Full || !node.IsHidden;
    }

    // The nodes to write as children: a node that is left out gives its place to its own children. An explicit stack, because the depth
    // of the tree is the file's choice.
    private static List<object> Shown(IReadOnlyList<SmartArtNode> children, DeckViewNodeBuilder builder)
    {
        var shown = new List<object>(children.Count);
        var pending = new Stack<SmartArtNode>();
        for (int i = children.Count - 1; i >= 0; i--)
        {
            pending.Push(children[i]);
        }

        while (pending.TryPop(out SmartArtNode? node))
        {
            if (IsVisibleIn(node, builder))
            {
                shown.Add(node);
                continue;
            }

            IReadOnlyList<SmartArtNode> below = node.Children;
            for (int i = below.Count - 1; i >= 0; i--)
            {
                pending.Push(below[i]);
            }
        }

        return shown;
    }

    private static DeckViewValue Token<T>(T? value)
        where T : struct, Enum
    {
        return DeckViewValue.FromToken(value?.ToString() ?? "custom");
    }

    private sealed class FrameContributor : DeckViewContributor<SmartArtFrame>
    {
        private static readonly DeckViewField s_smartArt = new("smartArt", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_nodes = new("nodes", DetailLevel.Content, DeckViewFieldKind.Nodes);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_smartArt, s_nodes];

        protected override void ContributeCore(SmartArtFrame node, DeckViewNodeBuilder builder)
        {
            SmartArtDiagram diagram = node.Diagram;
            List<KeyValuePair<string, DeckViewValue>> members = Describe(diagram, builder.Detail);
            if (builder.Detail == DetailLevel.Full && builder.Options.Scope is [{ } only] && ElementRef.TryOf(node, out ElementRef? own) && only.Equals(own))
            {
                members.Add(new("trace", Trace(node, builder.Options.Layout)));
            }

            _ = builder.Set(s_smartArt, DeckViewValue.FromObject(new DeckViewObject(members)));
            _ = builder.AddChildren(s_nodes, Shown(diagram.Nodes, builder));
        }

        // Why nodes are hidden, and what the layout engine did where there is one (FR-SMA-282). Both lists are cut, so that the trace keeps to a budget.
        private static DeckViewValue Trace(SmartArtFrame frame, ILayoutProvider? layout)
        {
            IReadOnlyList<HiddenNodeExplanation> hidden = frame.Diagram.ExplainHiddenNodes();
            var members = new List<KeyValuePair<string, DeckViewValue>>(3)
            {
                new("hidden", DeckViewValue.FromArray([.. hidden.Take(MaxTraceEntries).Select(static why => DeckViewValue.FromObject(new DeckViewObject(
                [
                    new("node", DeckViewValue.FromInteger(why.Node.Value)),
                    new("reason", DeckViewValue.FromToken(why.Reason.ToString())),
                    new("element", DeckViewValue.FromText(why.ElementPath)),
                ])))])),
            };
            bool cut = hidden.Count > MaxTraceEntries;
            if (layout?.LayoutSmartArt(frame, new SmartArtLayoutRequest(ProduceDrawing: false, ReportFit: false) { Trace = true }, default)?.Trace is { } trace)
            {
                // The steps that explain what a viewer sees come before the constraints.
                SmartArtTraceEntry[] entries = [.. trace.Entries.OrderBy(static entry => entry.Step == TraceStep.Constraint ? 1 : 0)];
                cut |= entries.Length > MaxTraceEntries;
                members.Add(new("entries", DeckViewValue.FromArray([.. entries.Take(MaxTraceEntries).Select(static entry => DeckViewValue.FromObject(new DeckViewObject(
                [
                    new("name", DeckViewValue.FromText(entry.PresentationName)),
                    new("node", DeckViewValue.FromInteger(entry.Node?.Value ?? 0)),
                    new("step", DeckViewValue.FromToken(entry.Step.ToString())),
                    new("element", DeckViewValue.FromText(entry.ElementPath)),
                    new("detail", DeckViewValue.FromText(entry.Detail)),
                ])))])));
            }

            if (cut)
            {
                members.Add(new("truncated", DeckViewValue.FromBoolean(true)));
            }

            return DeckViewValue.FromObject(new DeckViewObject(members));
        }

        private static List<KeyValuePair<string, DeckViewValue>> Describe(SmartArtDiagram diagram, DetailLevel detail)
        {
            SmartArtLayout layout = diagram.Layout;
            var layoutMembers = new List<KeyValuePair<string, DeckViewValue>>(2)
            {
                new("member", DeckViewValue.FromToken(layout == SmartArtLayout.Custom ? "custom" : layout.ToString())),
            };
            if (layout == SmartArtLayout.Custom && diagram.Definitions?.Layout?.Titles is [{ Value.Length: > 0 } title, ..])
            {
                layoutMembers.Add(new("name", DeckViewValue.FromText(title.Value)));
            }

            var members = new List<KeyValuePair<string, DeckViewValue>>(12)
            {
                new("layout", DeckViewValue.FromObject(new DeckViewObject(layoutMembers))),

                // The texts of the diagram are in it, so it is document text.
                new("summary", DeckViewValue.FromText(diagram.GetAccessibleSummary().AltTextCandidate)),
            };

            if (detail >= DetailLevel.Layout)
            {
                foreach (SmartArtLayoutInfo info in SmartArtLibrary.BuiltIn.Layouts)
                {
                    if (info.Layout == layout && layout != SmartArtLayout.Custom)
                    {
                        members.Add(new("category", DeckViewValue.FromToken(info.Category.ToString())));
                        members.Add(new("recommendedMaxNodes", DeckViewValue.FromInteger(info.RecommendedMaxNodes)));
                        members.Add(new("displayedDepth", DeckViewValue.FromInteger(info.DisplayedDepth)));
                        break;
                    }
                }

                members.Add(new("reversed", DeckViewValue.FromBoolean(diagram.IsReversed)));
            }

            if (detail >= DetailLevel.Style)
            {
                members.Add(new("colorStyle", Token(diagram.ColorStyle)));
                members.Add(new("quickStyle", Token(diagram.QuickStyle)));
            }

            if (detail >= DetailLevel.Full)
            {
                members.Add(new("drawing", DeckViewValue.FromToken(diagram.DrawingState switch
                {
                    SmartArtDrawingState.Fresh => "fresh",
                    SmartArtDrawingState.Stale => "stale",
                    _ => "absent",
                })));
                members.Add(new("customDefinitions", DeckViewValue.FromObject(new DeckViewObject(
                [
                    new("layout", DeckViewValue.FromBoolean(layout == SmartArtLayout.Custom)),
                    new("colors", DeckViewValue.FromBoolean(diagram.ColorStyle is null)),
                    new("quickStyle", DeckViewValue.FromBoolean(diagram.QuickStyle is null)),
                ]))));
                if ((diagram.Definitions?.Layout?.UniqueId ?? diagram.DocumentProperties?.LayoutTypeId) is { Length: > 0 } uniqueId)
                {
                    members.Add(new("layoutUniqueId", DeckViewValue.FromText(uniqueId)));
                }
            }

            return members;
        }
    }

    private sealed class NodeContributor : DeckViewContributor<SmartArtNode>
    {
        private static readonly DeckViewField s_id = new("id", DetailLevel.Content);
        private static readonly DeckViewField s_text = new("text", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_level = new("level", DetailLevel.Content);
        private static readonly DeckViewField s_isAssistant = new("isAssistant", DetailLevel.Content);
        private static readonly DeckViewField s_bounds = new("bounds", DetailLevel.Layout);
        private static readonly DeckViewField s_overrides = new("overrides", DetailLevel.Style);
        private static readonly DeckViewField s_fontSize = new("fontSizePt", DetailLevel.Style);
        private static readonly DeckViewField s_hidden = new("hidden", DetailLevel.Full);
        private static readonly DeckViewField s_hiddenReason = new("hiddenReason", DetailLevel.Full);

        // The reasons of a diagram, until the presentation changes: a diagram can have many hidden nodes.
        private static readonly ConditionalWeakTable<SmartArtDiagram, Tuple<long, FrozenDictionary<SmartArtNodeKey, HiddenReason>>> s_reasons = [];
        private static readonly DeckViewField s_modelId = new("modelId", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_parentTransition = new("parentTransitionText", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_siblingTransition = new("siblingTransitionText", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_children = new("children", DetailLevel.Content, DeckViewFieldKind.Nodes);

        public override IReadOnlyList<DeckViewField> Fields { get; } =
        [
            s_id, s_text, s_level, s_isAssistant, s_bounds, s_overrides, s_fontSize, s_hidden, s_hiddenReason, s_modelId, s_parentTransition,
            s_siblingTransition, s_children,
        ];

        protected override void ContributeCore(SmartArtNode node, DeckViewNodeBuilder builder)
        {
            _ = builder.Set(s_id, DeckViewValue.FromInteger(node.Key.Value));
            _ = builder.Set(s_text, DeckViewValue.FromText(SmartArtTextScope.TextOf(node)));
            _ = builder.Set(s_level, DeckViewValue.FromInteger(node.Level));
            _ = builder.Set(s_isAssistant, DeckViewValue.FromBoolean(node.IsAssistant));
            _ = builder.AddChildren(s_children, Shown(node.Children, builder));
            if (builder.Detail < DetailLevel.Layout)
            {
                return;
            }

            SmartArtDiagram diagram = node.Diagram;
            if (Bounds(node, diagram) is { } bounds)
            {
                _ = builder.Set(s_bounds, bounds);
            }

            if (builder.Detail >= DetailLevel.Style)
            {
                SmartArtShapeFormat? primary = node.Format.FindPrimary();
                if (primary is not null && Overrides(primary, diagram) is { Count: > 0 } overrides)
                {
                    _ = builder.Set(s_overrides, DeckViewValue.FromObject(new DeckViewObject(overrides)));
                }

                if (FontSize(node, primary, diagram) is { } size)
                {
                    _ = builder.Set(s_fontSize, DeckViewValue.FromNumber(size.ToPoints()));
                }
            }

            if (builder.Detail == DetailLevel.Full)
            {
                if (node.IsHidden)
                {
                    _ = builder.Set(s_hidden, DeckViewValue.FromBoolean(true));
                    if (ReasonOf(node, diagram) is { } reason)
                    {
                        _ = builder.Set(s_hiddenReason, DeckViewValue.FromToken(reason.ToString()));
                    }
                }

                _ = builder.Set(s_modelId, DeckViewValue.FromText(node.ModelId));
                SetTransition(builder, s_parentTransition, node.ParentTransition);
                SetTransition(builder, s_siblingTransition, node.SiblingTransition);
            }
        }

        private static HiddenReason? ReasonOf(SmartArtNode node, SmartArtDiagram diagram)
        {
            long version = diagram.FindAncestor<SmartArtFrame>()?.Presentation?.Version ?? 0;
            if (!s_reasons.TryGetValue(diagram, out Tuple<long, FrozenDictionary<SmartArtNodeKey, HiddenReason>>? known) || known.Item1 != version)
            {
                known = Tuple.Create(version, diagram.ExplainHiddenNodes().ToFrozenDictionary(static why => why.Node, static why => why.Reason));
                s_reasons.AddOrUpdate(diagram, known);
            }

            return known.Item2.TryGetValue(node.Key, out HiddenReason reason) ? reason : null;
        }

        private static void SetTransition(DeckViewNodeBuilder builder, DeckViewField field, SmartArtTransition? transition)
        {
            if (transition is not null && AgentText.GetText(transition.Text) is { Length: > 0 } text)
            {
                _ = builder.Set(field, DeckViewValue.FromText(text));
            }
        }

        // The box around the shapes that a current drawing holds for the node, on the slide.
        private static DeckViewValue? Bounds(SmartArtNode node, SmartArtDiagram diagram)
        {
            if (diagram.DrawingState != SmartArtDrawingState.Fresh || diagram.FindAncestor<SmartArtFrame>() is not { } frame
                || LayoutContributor.PageOf(frame) is not { } page)
            {
                return null;
            }

            long left = long.MaxValue;
            long top = long.MaxValue;
            long right = long.MinValue;
            long bottom = long.MinValue;
            foreach (SmartArtDrawingShape shape in node.GetDrawingShapes())
            {
                if (shape.Transform is { Offset: { } offset, Extent: { } extent })
                {
                    left = Math.Min(left, offset.X.Emu);
                    top = Math.Min(top, offset.Y.Emu);
                    right = Math.Max(right, offset.X.Emu + extent.Width.Emu);
                    bottom = Math.Max(bottom, offset.Y.Emu + extent.Height.Emu);
                }
            }

            if (left > right)
            {
                return null;
            }

            Rect2D origin = frame.GetSlideBounds(BoundsKind.Frame);
            SlideSize size = page.HomePresentation.SlideSize;
            long x = origin.X.Emu + left;
            long y = origin.Y.Emu + top;
            return DeckViewValue.FromObject(new DeckViewObject(
            [
                new("x", DeckViewValue.FromInteger(x)),
                new("y", DeckViewValue.FromInteger(y)),
                new("cx", DeckViewValue.FromInteger(right - left)),
                new("cy", DeckViewValue.FromInteger(bottom - top)),
                new("xPct", Percent(x, size.Width.Emu)),
                new("yPct", Percent(y, size.Height.Emu)),
                new("cxPct", Percent(right - left, size.Width.Emu)),
                new("cyPct", Percent(bottom - top, size.Height.Emu)),
            ]));
        }

        private static DeckViewValue Percent(long part, long whole)
        {
            return DeckViewValue.FromNumber(whole == 0 ? 0 : Math.Round(part * 100.0 / whole, 2, MidpointRounding.ToEven));
        }

        private static List<KeyValuePair<string, DeckViewValue>> Overrides(SmartArtShapeFormat shape, SmartArtDiagram diagram)
        {
            var members = new List<KeyValuePair<string, DeckViewValue>>(3);
            if (diagram.FindAncestor<SmartArtFrame>() is not { } frame || LayoutContributor.PageOf(frame) is not { } page)
            {
                return members;
            }

            EffectiveTheme theme = page.GetEffectiveTheme();
            if (shape.Fill is { } fill)
            {
                members.Add(new("fill", DeckViewValue.FromObject(new DeckViewObject(StyleContributor.FillMembers(fill, theme)))));
            }

            if (shape.Line is { } line)
            {
                List<KeyValuePair<string, DeckViewValue>> values = line.Fill is { } lineFill ? StyleContributor.FillMembers(lineFill, theme) : [];
                if (line.Width is { } width)
                {
                    values.Add(new("width", DeckViewValue.FromNumber(width.ToPoints())));
                }

                members.Add(new("line", DeckViewValue.FromObject(new DeckViewObject(values))));
            }

            if (shape.Geometry is { } geometry)
            {
                string name = geometry is PresetGeometry preset ? preset.Preset.ToString() : "custom";
                members.Add(new("geometry", DeckViewValue.FromToken(char.ToLowerInvariant(name[0]) + name[1..])));
            }

            return members;
        }

        // The fitted size of a current drawing, or else the size that the node's first run declares; an inherited size is not "known".
        private static Length? FontSize(SmartArtNode node, SmartArtShapeFormat? primary, SmartArtDiagram diagram)
        {
            if (primary is not null && SmartArtEffectiveValues.FittedSize(diagram, primary.Point) is { } fitted)
            {
                return fitted;
            }

            return node.Point.TextBody is { Paragraphs.Count: > 0 } body && body.Paragraphs[0].Items is [Run run, ..] ? run.Properties.Size : null;
        }
    }
}
