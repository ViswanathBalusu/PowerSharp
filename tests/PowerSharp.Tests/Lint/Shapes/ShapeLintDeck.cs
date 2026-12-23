// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Lint.Shapes;

/// <summary>One slide with shapes placed in points, the core lint rules, and the suggestions applied as an agent does.</summary>
internal sealed class ShapeLintDeck : IDisposable
{
    public ShapeLintDeck()
    {
        Presentation = NewPresentation();
        Slide = AddSlide(Presentation);
    }

    public Presentation Presentation { get; }

    public Slide Slide { get; }

    public ShapeCollection Shapes => Slide.Shapes.Shapes;

    public static Point2D At(double x, double y)
    {
        return new Point2D(Length.FromPoints(x), Length.FromPoints(y));
    }

    public static Rect2D Box(double x, double y, double width = 50, double height = 50)
    {
        return new Rect2D(At(x, y), new Size2D(Length.FromPoints(width), Length.FromPoints(height)));
    }

    public AutoShape Rectangle(double x, double y, double width = 50, double height = 50, string? text = null)
    {
        return Shapes.AddAutoShape(PresetShape.Rectangle, Box(x, y, width, height), text);
    }

    /// <summary>A group with one shape: a group is made of two, and the other one is removed.</summary>
    public GroupShape GroupOfOne(Shape child)
    {
        AutoShape other = Rectangle(300, 300);
        GroupShape group = Slide.Shapes.Group([child, other]);
        _ = group.Shapes.Remove(other);
        return group;
    }

    public static void Turn(Shape shape, double degrees, bool? flipVertical = null)
    {
        shape.Transform = new DeclaredTransform(null, null, Angle.FromDegrees(degrees), null, flipVertical);
    }

    public LintFinding[] Findings(string rule)
    {
        LintReport report = new DeckLinter(LintRuleRegistry.Core).Lint(Presentation);
        LintNote[] failed = [.. report.Notes.Where(static note => note.Kind == LintNoteKind.RuleFailed)];
        Assert.IsEmpty(failed, string.Join("; ", failed.Select(static note => note.Message)));
        return [.. report.Findings.Where(finding => finding.RuleId == rule)];
    }

    /// <summary>Applies the suggestion of the one finding of a rule and checks that the rule then finds nothing.</summary>
    public LintFinding FixAndRecheck(string rule)
    {
        LintFinding[] findings = Findings(rule);
        Assert.HasCount(1, findings, rule);
        Assert.IsNotEmpty(findings[0].SuggestedOps, rule);
        ApplyResult result = new OperationEngine(OperationRegistry.Core).Apply(Presentation, [.. findings[0].SuggestedOps], new ApplyOptions { Lint = false });
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        LintFinding[] left = Findings(rule);
        Assert.IsEmpty(left, string.Join("; ", left.Select(static finding => finding.Message)));
        return findings[0];
    }

    public void Dispose()
    {
        Presentation.Dispose();
    }
}
