// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Shapes;

/// <summary>PSL0910: groups nested too deeply. The first group below the limit is reported in each branch.</summary>
internal sealed class DeepNestingRule : ILintRule
{
    private const string Depth = "maxDepth";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL0910",
        LintRuleTarget.Slide,
        [new LintThreshold(Depth, 5, 1, 100, "The number of groups that may be inside one another.")]);

    public void Check(LintContext context)
    {
        double limit = context.GetThreshold(Depth);
        foreach (Shape shape in ShapeRules.AllOf(context))
        {
            if (shape is not GroupShape)
            {
                continue;
            }

            int depth = 1;
            for (GroupShape? parent = shape.ParentGroup; parent is not null; parent = parent.ParentGroup)
            {
                depth++;
            }

            if (depth != (int)limit + 1)
            {
                continue;
            }

            var reference = ElementRef.Of(shape);
            context.Report(
                reference,
                "The group is at level {depth}.",
                [new LintValue("depth", depth)],
                ShapeRules.IsLocked(shape, ShapeLockFlags.Ungrouping) ? null : [new UngroupOperation { Target = reference.ToString() }]);
        }
    }
}
