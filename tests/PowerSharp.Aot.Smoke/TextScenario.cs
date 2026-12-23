// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Aot.Smoke;

/// <summary>The text steps of the NativeAOT smoke app (T11.26.04, NFR-TXT-008): editing, search and replace, Markdown and the text of the DeckView.</summary>
internal static class TextScenario
{
    public static bool Run(ISmokeHost host)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            Text();
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"SMOKE text PASS {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:0}"));
            return true;
        }
#pragma warning disable CA1031 // The smoke app reports any failure of a step.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            host.WriteLine("SMOKE text FAIL " + exception);
            return false;
        }
    }

    private static void Text()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        TextBody body = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(400), Length.FromPoints(200)), "Plan").EnsureTextBody();
        body.SetText("Revenue plan\nCosts");
        Run run = body.Paragraphs[0].AppendRun(" 2026");
        run.Properties.Bold = true;
        Require(run.GetEffective().Bold, "The effective value of an edited run is wrong.");
        Require(presentation.FindText("revenue").Count == 1, "The literal search found another number of matches.");
        Require(presentation.ReplaceText(@"20(\d\d)", "FY$1", new TextSearchOptions { UseRegex = true }).Replaced == 1, "The regular expression replaced nothing.");
        body.SetMarkdown("**Bold** and *italic*\n\n- one\n- two");
        Require(body.ToMarkdown().Contains("**Bold**", StringComparison.Ordinal), "Markdown did not come back.");
        DeckView view = presentation.Describe(new DescribeOptions { Detail = DetailLevel.Full });
        Require(view.ToJson().Contains("italic", StringComparison.Ordinal), "The DeckView does not hold the text.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
