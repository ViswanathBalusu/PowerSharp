// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Shapes;

/// <summary>What the shape lint rules of chapter 09 share.</summary>
internal static class ShapeRules
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () =>
    [
        new ShapeNameRule(), new SingleChildGroupRule(), new NearMissConnectorRule(), new BrokenConnectorRule(), new NearRightAngleRule(),
        new UpsideDownTextRule(), new DegenerateShapeRule(), new DuplicateShapeRule(), new UnevenSpacingRule(), new DeepNestingRule(),
    ]);

    /// <summary>Every shape of the slide, groups before their shapes, in paint order.</summary>
    internal static List<Shape> AllOf(LintContext context)
    {
        return ShapeCollection.ListSubtrees([.. context.Slide.Shapes.Shapes]);
    }

    internal static bool IsLocked(Shape shape, ShapeLockFlags flag)
    {
        return (shape.Locks & flag) != 0;
    }

    internal static string Text(Shape shape)
    {
        return (shape as PowerSharp.RichText.ITextBodyOwner)?.TextBody is { } body ? string.Join('\n', body.Paragraphs.Select(static paragraph => paragraph.Text)) : string.Empty;
    }
}

/// <summary>PSL0901: a shape without a name, or with the name of another shape of its slide (spec 09 section 12.5).</summary>
internal sealed class ShapeNameRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0901", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        List<Shape> shapes = ShapeRules.AllOf(context);
        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (Shape shape in shapes)
        {
            _ = taken.Add(shape.Name);
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Shape shape in shapes)
        {
            if (shape.Name.Length > 0 && seen.Add(shape.Name))
            {
                continue;
            }

            string stem = shape.Name.Length > 0 ? shape.Name : shape.Kind.ToString();
            int number = 2;
            string name = shape.Name.Length > 0 ? stem + " 2" : stem + " " + shape.Id.ToString(CultureInfo.InvariantCulture);
            while (!taken.Add(name))
            {
                name = stem + " " + (++number).ToString(CultureInfo.InvariantCulture);
            }

            var reference = ElementRef.Of(shape);
            context.Report(
                reference,
                shape.Name.Length == 0 ? "The shape has no name." : "Another shape of the slide has this name.",
                suggestedOps: [new SetShapeNameOperation { Target = reference.ToString(), Name = name }]);
        }
    }
}
