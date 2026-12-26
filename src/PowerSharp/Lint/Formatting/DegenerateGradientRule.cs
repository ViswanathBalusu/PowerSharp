// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Formatting;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Lint.Style;

/// <summary>What the formatting lint rules of chapter 10 share.</summary>
internal static class StyleRules
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () =>
    [
        new DegenerateGradientRule(), new InvisibleShapeRule(), new NearInvisibleFillRule(), new ThinLineRule(), new DistortedPictureFillRule(),
        new EffectRadiusRule(), new ApproximateRenderingRule(), new UnresolvedLinkedImageRule(), new LowResolutionFillRule(), new EffectClutterRule(),
    ]);

    /// <summary>Every shape of the slide with a fill, line and effects of its own: auto shapes, connectors and pictures.</summary>
    internal static IEnumerable<Shape> Formatted(LintContext context)
    {
        return ShapeCollection.ListSubtrees([.. context.Slide.Shapes.Shapes]).Where(static shape => shape is AutoShape or Connector or PictureFrame && !shape.IsHidden);
    }

    internal static bool HasText(Shape shape)
    {
        return Shapes.ShapeRules.Text(shape).Length > 0;
    }

    internal static FillSpecJson Fill(string json)
    {
        return new FillSpecJson(JsonElement.Parse(json));
    }

    internal static SetEffectsOperation Effects(ElementRef target, string json, bool merge = true)
    {
        return new SetEffectsOperation { Targets = [target.ToString()], Effects = new EffectsSpecJson(JsonElement.Parse(json)), Merge = merge };
    }

    /// <summary>The names, as <c>setEffects</c> knows them, of the effects of a list.</summary>
    internal static List<string> NamesOf(EffectList list)
    {
        var names = new List<string>();
        foreach ((string name, object? effect) in new (string, object?)[]
        {
            ("softEdge", list.SoftEdge), ("blur", list.Blur), ("fillOverlay", list.FillOverlay), ("reflection", list.Reflection), ("innerShadow", list.InnerShadow),
            ("presetShadow", list.PresetShadow), ("glow", list.Glow), ("outerShadow", list.OuterShadow),
        })
        {
            if (effect is not null)
            {
                names.Add(name);
            }
        }

        return names;
    }
}

/// <summary>PSL1001: a gradient whose stops all show the same color.</summary>
internal sealed class DegenerateGradientRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL1001", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        EffectiveTheme? theme = null;
        foreach (Shape shape in StyleRules.Formatted(context))
        {
            if (shape is not AutoShape || shape.GetEffectiveFormat().Fill.Value is not GradientFill gradient || gradient.Stops.Count == 0)
            {
                continue;
            }

            theme ??= context.Slide.GetEffectiveTheme();
            ColorF first = theme.Resolve(gradient.Stops[0].Color);
            if (gradient.Stops.Any(stop => theme.Resolve(stop.Color) != first))
            {
                continue;
            }

            var buffer = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(buffer))
            {
                ColorLiteralJson.Write(writer, gradient.Stops[0].Color);
            }

            var reference = ElementRef.Of(shape);
            string color = System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
            context.Report(
                reference,
                suggestedOps: [new SetFillOperation { Targets = [reference.ToString()], Fill = StyleRules.Fill("{\"type\":\"solid\",\"color\":" + color + "}") }]);
        }
    }
}
