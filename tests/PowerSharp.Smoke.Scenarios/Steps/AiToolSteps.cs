// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;
using PowerSharp.Ai.Export;
using PowerSharp.Conversion;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>
/// The agent tool steps (T39.22.02, FR-AIS-010): every tool of <see cref="PowerSharpTools"/> is called on one deck through <see cref="AIFunction"/>, as an app without reflection calls
/// it, and every answer is checked against the JSON schema that the tool publishes. A tool without a call here fails the last step.
/// </summary>
public static class AiToolSteps
{
    private const string Outline =
        """{"outline":{"title":"Plan","slides":[{"kind":"title","title":"Plan"},{"kind":"bullets","title":"Goals","bullets":[{"text":"Grow"}]}]}}""";

    // In the order in which they run: the first call builds the deck. TEXT stands for the ref of the shape with the text that find_text found.
    private static readonly (string Tool, string Arguments)[] s_calls =
    [
        ("build_from_outline", Outline),
        ("describe_presentation", """{"detail":"layout"}"""),
        ("describe_slide", """{"slide":"slide#2"}"""),
        ("describe_template", "{}"),
        ("find_text", """{"query":"Goals"}"""),
        ("explain_text_layout", """{"target":"TEXT"}"""),
        ("measure_text", """{"target":"TEXT"}"""),
        ("explain_formatting", """{"target":"TEXT/text"}"""),
        ("render_slide", """{"slide":"slide#1","maxLongEdge":320}"""),
        ("render_contact_sheet", """{"maxLongEdge":320}"""),
        ("lint_presentation", "{}"),
        ("inspect_document", "{}"),
        ("scan_security", "{}"),
        ("check_accessibility", "{}"),
        ("check_brand_kit", """{"kit":{"allowedFonts":["Contoso Text"]}}"""),
        ("derive_brand_kit", "{}"),
        ("export_presentation", """{"format":"pdf","output":{"target":"smoke.pdf"}}"""),
        ("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#1"]}]}"""),
        ("undo", "{}"),
        ("get_schema", """{"name":"operations/setText"}"""),
    ];

    /// <summary>Makes the steps: one for each tool, then <c>tools.all</c>.</summary>
    /// <returns>The steps. They share one deck, so they run once and in this order.</returns>
    public static IReadOnlyList<SmokeStep> CreateAll()
    {
        var state = new State();
        return
        [
            .. s_calls.Select(call => new SmokeStep("tool." + call.Tool, host => Call(state, call.Tool, call.Arguments, host))),
            new SmokeStep("tools.all", _ => CheckAll(state)),
        ];
    }

    private static void Call(State state, string name, string arguments, ISmokeHost host)
    {
        AIFunction? tool = state.Tools.SingleOrDefault(item => string.Equals(item.Name, name, StringComparison.Ordinal));
        SmokeFailureException.ThrowUnless(tool is not null, "There is no tool " + name + ".");
        var values = new AIFunctionArguments();
        foreach (JsonProperty member in JsonElement.Parse(arguments.Replace("TEXT", state.Text, StringComparison.Ordinal)).EnumerateObject())
        {
            values[member.Name] = member.Value;
        }

        // A smoke step is synchronous and runs on a thread without a synchronization context.
        object? result = tool!.InvokeAsync(values).AsTask().GetAwaiter().GetResult();
        string text = result as string ?? ((IEnumerable<AIContent>)result!).OfType<TextContent>().Single().Text;
        host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"tool {name}: {text.Length} characters"));
        var json = JsonElement.Parse(text);
        SmokeFailureException.ThrowUnless(!json.TryGetProperty("error", out JsonElement error), name + ": " + error);
        SmokeFailureException.ThrowUnless(tool.ReturnJsonSchema is not null, name + " has no schema of its result.");
        JsonSchemaValidationResult check = JsonSchemaValidator.Create(tool.ReturnJsonSchema!.Value).Validate(json);
        SmokeFailureException.ThrowUnless(check.IsValid, name + ": " + string.Join("; ", check.Violations.Take(5).Select(static item => item.InstancePointer + " " + item.Message)));
        if (string.Equals(name, "find_text", StringComparison.Ordinal))
        {
            // The shape around the text that was found.
            state.Text = json.GetProperty("matches")[0].GetProperty("ref").GetString()!.Split("/text")[0];
        }
    }

    private static void CheckAll(State state)
    {
        string[] missing = [.. state.Tools.Select(static tool => tool.Name).Except(s_calls.Select(static call => call.Tool), StringComparer.Ordinal)];
        SmokeFailureException.ThrowUnless(missing.Length == 0, "No step calls " + string.Join(", ", missing) + ".");
        SmokeFailureException.ThrowUnless(state.Exported is [(byte)'%', (byte)'P', (byte)'D', (byte)'F', (byte)'-', ..], "The export is not a PDF.");

        // The slide that apply_operations deleted is back after undo.
        SmokeFailureException.ThrowUnless(state.Session.GetDecks().Single().SlideCount == 2, "The deck does not have its two slides.");
        state.Session.Dispose();
    }

    private sealed class State : IExportOutputResolver
    {
        public State()
        {
            Session = new PresentationSession();
            Tools = PowerSharpTools.Create(new ToolsetOptions
            {
                Session = Session,
                IncludeReportTools = true,
                Exporter = ExportOperations.Default,
                ExportHost = new ExportHostServices(this, ExportSecretResolvers.None),
            });
        }

        public PresentationSession Session { get; }

        public IReadOnlyList<AIFunction> Tools { get; }

        public string Text { get; set; } = string.Empty;

        public byte[] Exported { get; private set; } = [];

        public ValueTask<ExportOutputTarget?> ResolveAsync(string target, bool overwrite, CancellationToken ct)
        {
            return ValueTask.FromResult<ExportOutputTarget?>(new Target(this));
        }

        private sealed class Target(State state) : ExportOutputTarget
        {
            private readonly MemoryStream _stream = new();

            public override ValueTask<Stream> OpenAsync(string mediaType, CancellationToken ct)
            {
                return ValueTask.FromResult<Stream>(_stream);
            }

            public override ValueTask CommitAsync(CancellationToken ct)
            {
                // The exporter may have closed the stream; its bytes stay.
                state.Exported = _stream.ToArray();
                return ValueTask.CompletedTask;
            }
        }
    }
}
