// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Aot.Smoke;

/// <summary>The agent tools step of the NativeAOT smoke app (T39.01.02, FR-AIS-010): tools are called through <see cref="AIFunction"/> without reflection.</summary>
internal static class AiToolSmoke
{
    public static bool Run(ISmokeHost host)
    {
        using var session = new PresentationSession();
        IReadOnlyList<AIFunction> tools = PowerSharpTools.Create(new ToolsetOptions { Session = session, IncludeReportTools = true });
        (string Tool, string Arguments)[] calls =
        [
            ("build_from_outline", """{"outline":{"title":"Plan","slides":[{"kind":"title","title":"Plan"},{"kind":"bullets","title":"Goals","bullets":[{"text":"Grow"}]}]}}"""),
            ("describe_presentation", """{"detail":"layout"}"""),
            ("find_text", """{"query":"Goals"}"""),
            ("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#1"]}]}"""),
            ("lint_presentation", "{}"),
            ("scan_security", "{}"),
            ("render_slide", """{"slide":"slide#1","maxLongEdge":320}"""),
            ("undo", "{}"),
            ("get_schema", """{"name":"operations/setText"}"""),
        ];
        foreach ((string name, string arguments) in calls)
        {
            AIFunction tool = tools.Single(item => item.Name == name);
            var values = new AIFunctionArguments();
            foreach (JsonProperty member in JsonElement.Parse(arguments).EnumerateObject())
            {
                values[member.Name] = member.Value;
            }

            object? result = tool.InvokeAsync(values).AsTask().GetAwaiter().GetResult();
            string text = result as string ?? ((AIContent[])result!).OfType<TextContent>().Single().Text;
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"tool {name}: {text.Length} characters"));
            if (JsonElement.Parse(text).TryGetProperty("error", out JsonElement error))
            {
                host.WriteLine(error.ToString());
                return false;
            }
        }

        return session.GetDecks().Single().SlideCount == 2;
    }
}
