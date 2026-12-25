// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

/// <summary>One slide with the metric test font, the layout lint rules on its measurement, and the suggestions applied as an agent does.</summary>
internal sealed class LayoutLintDeck : System.IDisposable
{
    private readonly FitTestDeck _deck = new();

    public LayoutLintDeck()
    {
        Measurement = new LayoutMeasurement(null, _deck.Fonts);
    }

    public Presentation Presentation => _deck.Presentation;

    public Slide Slide => _deck.Slide;

    public LayoutMeasurement Measurement { get; }

    /// <summary>Adds a text box without insets whose text has the given size.</summary>
    public AutoShape Box(string text, double x = 100, double y = 100, double width = 200, double height = 24, double size = 20)
    {
        AutoShape shape = Slide.Shapes.Shapes.AddTextBox(FitTestDeck.Bounds(x, y, width, height), text);
        TextBody body = shape.TextBody!;
        body.Properties.InsetLeft = body.Properties.InsetTop = body.Properties.InsetRight = body.Properties.InsetBottom = PowerSharp.Primitives.Length.Zero;
        FitTestDeck.SetSize(body, size);
        return shape;
    }

    public static SolidFill Solid(byte r, byte g, byte b)
    {
        return new SolidFill(ColorSpec.FromSrgb(r, g, b));
    }

    public static void Color(AutoShape shape, byte r, byte g, byte b)
    {
        foreach (Run run in shape.TextBody!.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            run.Properties.Fill = Solid(r, g, b);
        }
    }

    public LintFinding[] Findings(string rule)
    {
        LintReport report = new DeckLinter(new LintRuleRegistryBuilder().Add(new RenderingLintModule(Measurement)).Build())
            .Lint(Presentation, LintOptions.Default.WithRule(rule, new LintRuleSettings { Enabled = true }));
        LintNote[] failed = [.. report.Notes.Where(static note => note.Kind == LintNoteKind.RuleFailed)];
        Assert.IsEmpty(failed, string.Join("; ", failed.Select(static note => note.Message)));
        return [.. report.Findings.Where(finding => finding.RuleId == rule)];
    }

    public void Apply(LintFinding finding)
    {
        Assert.IsNotEmpty(finding.SuggestedOps);
        ApplyResult result = Apply([.. finding.SuggestedOps]);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
    }

    /// <summary>Applies operations with the layout services and the test font.</summary>
    public ApplyResult Apply(DeckOperation[] operations)
    {
        return new OperationEngine(OperationRegistry.Core).Apply(Presentation, operations, new ApplyOptions { Lint = false, Layout = RenderingLayoutServices.Create(_deck.Fonts) });
    }

    /// <summary>Applies the suggestion of the one finding of a rule and checks that the rule then finds nothing.</summary>
    public LintFinding FixAndRecheck(string rule)
    {
        LintFinding[] findings = Findings(rule);
        Assert.HasCount(1, findings);
        Apply(findings[0]);
        LintFinding[] left = Findings(rule);
        Assert.IsEmpty(left, string.Join("; ", left.Select(static finding => finding.Message)));
        return findings[0];
    }

    public void Dispose()
    {
        Measurement.Dispose();
        _deck.Dispose();
    }
}
