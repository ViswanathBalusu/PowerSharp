// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Style;

/// <summary>PSL1002: a shape that shows nothing. Placeholders and hot spots with an action are meant to be so.</summary>
internal sealed class InvisibleShapeRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL1002", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        foreach (Shape shape in StyleRules.Formatted(context))
        {
            if (shape is PictureFrame || shape.Placeholder is not null || StyleRules.HasText(shape) || shape.ClickAction is not null || shape.HoverAction is not null)
            {
                continue;
            }

            EffectiveShapeFormat format = shape.GetEffectiveFormat();
            bool filled = shape is AutoShape && format.Fill.Value is not NoFill;
            if (filled || format.Line.IsVisible || format.Shape3D.Value is not null || format.Effects.Value is EffectDag
                || (format.Effects.Value is EffectList list && !list.IsEmpty))
            {
                continue;
            }

            var reference = ElementRef.Of(shape);
            context.Report(
                reference,
                suggestedOps: (shape.Locks & ShapeLockFlags.Select) != 0 ? null : [new DeleteElementOperation { Targets = [reference.ToString()] }]);
        }
    }
}
