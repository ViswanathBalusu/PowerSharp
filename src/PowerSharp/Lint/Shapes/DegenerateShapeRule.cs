// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.AgentInterface.Lint.Shapes;

/// <summary>PSL0906: a shape that cannot be seen because it has no area or no path.</summary>
internal sealed class DegenerateShapeRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0906", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        foreach (Shape shape in ShapeRules.AllOf(context))
        {
            string? detail = Why(shape);
            if (detail is null)
            {
                continue;
            }

            var reference = ElementRef.Of(shape);
            context.Report(
                reference,
                detail,
                suggestedOps: ShapeRules.IsLocked(shape, ShapeLockFlags.Select) ? null : [new DeleteElementOperation { Targets = [reference.ToString()] }]);
        }
    }

    private static string? Why(Shape shape)
    {
        // Text shows even in a shape without area, such as a box that is yet to grow.
        if (shape is Connector or GroupShape || ShapeRules.Text(shape).Length > 0)
        {
            return null;
        }

        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        bool noWidth = frame.Width.Emu == 0;
        bool noHeight = frame.Height.Emu == 0;
        ShapeGeometry geometry = shape.CurrentGeometry;
        bool isLine = geometry is PresetGeometry preset
            ? preset.Preset.ToString().Contains("Line", System.StringComparison.Ordinal) || preset.Preset.ToString().Contains("Connector", System.StringComparison.Ordinal)
            : geometry is CustomGeometry && !(noWidth && noHeight);
        if ((noWidth || noHeight) && !isLine)
        {
            return "Its width or height is zero.";
        }

        return geometry is CustomGeometry custom && custom.Paths.All(static path => path.Commands.Count == 0 || (path.Fill == PathFillMode.None && !path.Stroke))
            ? "Its geometry draws no path."
            : null;
    }
}
