// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tests.Fonts;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Agent.Lint.Fixtures;

/// <summary>
/// One slide without placeholders and only the given fonts, in which every character is half as wide as the font size and a line is 1.2 times as high. It runs the
/// rules that measure and applies their suggestions as an agent does.
/// </summary>
internal sealed class FontLintDeck : IDisposable
{
    public const string Main = "Main Font";

    private readonly LayoutMeasurement _measurement;

    public FontLintDeck(params byte[][] others)
    {
        Fonts = EmbeddingTestFont.CreateProvider([EmbeddingTestFont.Create(Main), .. others]);
        Presentation = Presentation.Create();
        Slide = Presentation.Slides.Add(Presentation.Layouts[0]);
        foreach (Shape placeholder in Slide.Shapes.Shapes.ToArray())
        {
            _ = Slide.Shapes.Shapes.Remove(placeholder);
        }

        _measurement = new LayoutMeasurement(null, Fonts);
    }

    public Presentation Presentation { get; }

    public Slide Slide { get; }

    public FontProvider Fonts { get; }

    /// <summary>Adds a text box without insets and with a fixed size.</summary>
    public TextBody Box(string text, string font = Main, double width = 200, double height = 100, double size = 20, Autofit? autofit = null)
    {
        AutoShape shape = Slide.Shapes.Shapes.AddTextBox(FitTestDeck.Bounds(100, 100, width, height), text);
        TextBody body = shape.TextBody!;
        body.Properties.InsetLeft = body.Properties.InsetTop = body.Properties.InsetRight = body.Properties.InsetBottom = Length.Zero;
        body.Properties.Autofit = autofit ?? new Autofit.None();
        body.Properties.Wrap = TextWrapping.Square;
        FitTestDeck.SetSize(body, size);
        EmbeddingTestFont.SetFont(body, font);
        return body;
    }

    /// <summary>Gets or sets the options of the runs.</summary>
    public LintOptions Options { get; set; } = LintOptions.Default;

    public LintFinding[] Findings(string rule)
    {
        LintReport report = new DeckLinter(new LintRuleRegistryBuilder().Add(new RenderingLintModule(_measurement)).Build()).Lint(Presentation, Options);
        LintNote[] failed = [.. report.Notes.Where(static note => note.Kind == LintNoteKind.RuleFailed)];
        Assert.IsEmpty(failed, string.Join("; ", failed.Select(static note => note.Message)));
        return [.. report.Findings.Where(finding => finding.RuleId == rule)];
    }

    /// <summary>Applies the suggestions of the one finding of a rule and checks that the rule then finds nothing.</summary>
    public LintFinding FixAndRecheck(string rule)
    {
        LintFinding[] findings = Findings(rule);
        Assert.HasCount(1, findings, rule);
        Assert.IsNotEmpty(findings[0].SuggestedOps, rule);
        var options = new ApplyOptions { Lint = false, Layout = RenderingLayoutServices.Create(Fonts) };
        ApplyResult result = new OperationEngine(OperationRegistry.Core).Apply(Presentation, [.. findings[0].SuggestedOps], options);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        LintFinding[] left = Findings(rule);
        Assert.IsEmpty(left, string.Join("; ", left.Select(static finding => finding.Message)));
        return findings[0];
    }

    /// <summary>Finds every member of a name in JSON, in document order.</summary>
    public static List<JsonElement> Members(string json, string name)
    {
        var found = new List<JsonElement>();
        Visit(JsonElement.Parse(json));
        return found;

        void Visit(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    if (property.Name == name)
                    {
                        found.Add(property.Value);
                    }

                    Visit(property.Value);
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in element.EnumerateArray())
                {
                    Visit(item);
                }
            }
        }
    }

    public void Dispose()
    {
        _measurement.Dispose();
        Fonts.Dispose();
        Presentation.Dispose();
    }
}
