// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Shapes;

/// <summary>PSL0902: a group with a single shape in it.</summary>
internal sealed class SingleChildGroupRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0902", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        foreach (Shape shape in ShapeRules.AllOf(context))
        {
            if (shape is GroupShape { Shapes.Count: 1 })
            {
                var reference = ElementRef.Of(shape);
                context.Report(
                    reference,
                    suggestedOps: ShapeRules.IsLocked(shape, ShapeLockFlags.Ungrouping) ? null : [new UngroupOperation { Target = reference.ToString() }]);
            }
        }
    }
}
