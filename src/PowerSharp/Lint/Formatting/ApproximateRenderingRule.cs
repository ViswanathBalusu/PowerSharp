// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Formatting;
using PowerSharp.Formatting;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Style;

/// <summary>PSL1007: formatting that is drawn only about as PowerPoint draws it: 3D, effect graphs and sketched lines.</summary>
internal sealed class ApproximateRenderingRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL1007", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        foreach (Shape shape in StyleRules.Formatted(context))
        {
            EffectiveShapeFormat format = shape.GetEffectiveFormat();
            var reference = ElementRef.Of(shape);
            var kinds = new List<string>();
            var operations = new List<DeckOperation>();
            if (format.Shape3D.Value is not null || format.Scene3D.Value is not null)
            {
                kinds.Add("3D");
                operations.Add(new Set3DOperation
                {
                    Targets = [reference.ToString()],
                    Scene = new ThreeDSpecJson(JsonElement.Parse("null")),
                    Shape = new ThreeDSpecJson(JsonElement.Parse("null")),
                });
            }

            if (format.Effects.Value is EffectDag)
            {
                kinds.Add("effect graph");
                operations.Add(StyleRules.Effects(reference, "\"none\"", merge: false));
            }

            if (format.Line.IsVisible && format.Line.Sketch.Value is { Type: not LineSketchType.None })
            {
                kinds.Add("sketched line");
                operations.Add(new SetLineOperation { Targets = [reference.ToString()], Line = new LineSpecJson(JsonElement.Parse("{\"sketch\":\"none\"}")) });
            }

            if (kinds.Count > 0)
            {
                context.Report(reference, "It uses: " + string.Join(", ", kinds) + ".", suggestedOps: operations);
            }
        }
    }
}
