// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Text;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agent.Scenarios;

/// <summary>
/// Runs a <see cref="Scenario"/> (T38.15.01, TR-AIX-005): it makes the starting deck and does what an agent does with it, through the JSON forms that an agent sees. Views, lint reports
/// and results are read as JSON, and operations, those that lint suggests included, are sent as JSON requests.
/// </summary>
/// <remarks>No model, no network, no font of the machine and no clock is involved, so a scenario gives the same result on every host.</remarks>
public static class ScenarioRunner
{
    /// <summary>Runs a scenario.</summary>
    /// <param name="scenario">The scenario.</param>
    /// <returns>The report, which names the first step that failed.</returns>
    /// <exception cref="ScenarioFormatException">The scenario is not well formed, for example a step uses a name that no earlier step bound.</exception>
    public static ScenarioReport Run(Scenario scenario)
    {
        return Run(scenario, null);
    }

    // The findings of all rules in the deck that the steps leave behind go to seeLast.
    internal static ScenarioReport Run(Scenario scenario, Action<LintReport>? seeLast)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        using var run = new ScenarioRun();
        ScenarioStep[] steps = [scenario.Start, .. scenario.Steps];
        for (int i = 0; i < steps.Length; i++)
        {
            if (run.Execute(steps[i]) is { } failure)
            {
                return new ScenarioReport(scenario.Id, steps.Length, i, failure);
            }
        }

        seeLast?.Invoke(run.LintAll());
        return new ScenarioReport(scenario.Id, steps.Length, steps.Length, null);
    }
}

// The state of one run: the deck, the services over it, and what the steps named.
internal sealed class ScenarioRun : IDisposable
{
    private const int MaxDiffLength = 6_000;

    private readonly TestClock _clock = new();
    private readonly LayoutMeasurement _measurement = new(new RenderOptions { Fonts = ScenarioFonts.Options });
    private readonly OperationEngine _engine;
    private readonly DeckLinter _linter;
    private readonly Dictionary<string, JsonNode?> _names = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DeckState> _checkpoints = new(StringComparer.Ordinal);
    private readonly Dictionary<string, VisionImage> _images = new(StringComparer.Ordinal);
    private Presentation? _deck;
    private ApplyResult? _lastBatch;

    internal ScenarioRun()
    {
        _linter = new DeckLinter(RegistryOf(_measurement));
        _engine = new OperationEngine(OperationRegistry.Core, null, _linter);
    }

    // The rules that the steps lint and fix run: those of the library and of the rendering package.
    internal static IReadOnlyList<LintRuleDescriptor> LintRules { get; } = ReadRules();

    // What the last step gave, the result of the last batch and what was wrong with its request, for the agent task suite, which runs the steps itself (T36.09.02).
    internal JsonNode? LastResult { get; private set; }

    internal JsonNode? LastBatch => _lastBatch is { } batch ? JsonNode.Parse(batch.ToJson(_engine.Registry)) : null;

    internal JsonArray LastOperations { get; private set; } = [];

    internal IReadOnlyList<RequestError> LastRequestErrors { get; private set; } = [];

    internal Presentation Deck => _deck ?? throw new InvalidOperationException("The scenario has no deck yet.");

    public void Dispose()
    {
        _measurement.Dispose();
        _deck?.Dispose();
    }

    // Does a step, checks its assertions and binds its names.
    internal StepFailure? Execute(ScenarioStep step)
    {
        JsonNode? result;
        try
        {
            LastRequestErrors = [];
            result = Do(step, ScenarioJson.Object(Substitute(WithoutChecks(step.Body), step.Place), step.Place));
            LastResult = result;
        }
        catch (StepFailedException failed)
        {
            return Failure(step, [failed.Message], failed.Diff);
        }
        catch (Exception exception) when (exception is not (ScenarioFormatException or UnitTestAssertException))
        {
            return Failure(step, [exception.GetType().Name + ": " + exception.Message], string.Empty);
        }

        var messages = new List<string>();
        var diffs = new StringBuilder();
        foreach (ScenarioAssertion assertion in step.Expect)
        {
            if (assertion.Check(result, Substitute) is { } failed)
            {
                messages.Add(failed.Message);
                diffs.Append(Shorten(failed.Diff));
            }
        }

        foreach ((string name, JsonObject selector) in step.Bind)
        {
            string pointer = step.Place + "/bind/" + name;
            if (ScenarioSelector.TryFind(result, ScenarioJson.Object(Substitute(selector, pointer), pointer), pointer, out JsonNode? value, out string? problem))
            {
                _names[name] = value?.DeepClone();
            }
            else
            {
                messages.Add(pointer + ": " + problem);
            }
        }

        return messages.Count == 0 ? null : Failure(step, messages, diffs.ToString());
    }

    // Begins with a deck that is there as a file.
    internal void Open(byte[] file)
    {
        Load(file);
    }

    internal byte[] Save()
    {
        return ScenarioDecks.Save(Deck);
    }

    internal LintReport LintAll()
    {
        return Lint(null, [], string.Empty);
    }

    private static IReadOnlyList<LintRuleDescriptor> ReadRules()
    {
        using var measurement = new LayoutMeasurement();
        return RegistryOf(measurement).Rules;
    }

    private static LintRuleRegistry RegistryOf(LayoutMeasurement measurement)
    {
        return new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement)).Build();
    }

    private static JsonObject WithoutChecks(JsonObject body)
    {
        return new JsonObject(body.Where(static member => member.Key is not ("expect" or "bind")).Select(static member => KeyValuePair.Create(member.Key, member.Value?.DeepClone())));
    }

    private static string Shorten(string text)
    {
        return text.Length <= MaxDiffLength ? text : text[..MaxDiffLength] + "\n... (" + (text.Length - MaxDiffLength).ToString(CultureInfo.InvariantCulture) + " more characters)\n";
    }

    // "${name}" alone stands for the value that was bound, with its type; inside a longer text it stands for the text of the value.
    private JsonNode? Substitute(JsonNode? node, string pointer)
    {
        switch (node)
        {
            case JsonObject members:
                return new JsonObject(members.Select(member => KeyValuePair.Create(member.Key, Substitute(member.Value, pointer + "/" + member.Key))));
            case JsonArray items:
                return new JsonArray([.. items.Select((item, i) => Substitute(item, pointer + "/" + i.ToString(CultureInfo.InvariantCulture)))]);
            case JsonValue value when value.GetValueKind() == JsonValueKind.String:
                string text = value.GetValue<string>();
                int start = text.IndexOf("${", StringComparison.Ordinal);
                if (start < 0)
                {
                    return value.DeepClone();
                }

                var built = new StringBuilder();
                int from = 0;
                for (; start >= 0; start = text.IndexOf("${", from, StringComparison.Ordinal))
                {
                    int end = text.IndexOf('}', start);
                    string name = end < 0 ? string.Empty : text[(start + 2)..end];
                    if (!_names.TryGetValue(name, out JsonNode? bound))
                    {
                        throw new ScenarioFormatException(pointer, "No earlier step binds the name '" + name + "'.");
                    }

                    if (start == 0 && end == text.Length - 1)
                    {
                        return bound?.DeepClone();
                    }

                    built.Append(text, from, start - from).Append(bound?.ToString());
                    from = end + 1;
                }

                return JsonValue.Create(built.Append(text, from, text.Length - from).ToString());
            default:
                return node?.DeepClone();
        }
    }

    private StepFailure Failure(ScenarioStep step, IReadOnlyList<string> messages, string diff)
    {
        string changes = string.Empty;
        string[] operations = [];
        if (_lastBatch is { } batch)
        {
            operations =
            [
                .. batch.Operations.Select(static operation => operation.ToString()),
                .. batch.Errors.Select(static error => (error.OperationIndex is { } index ? index.ToString(CultureInfo.InvariantCulture) + " " : string.Empty) + error + (error.Hint is null ? string.Empty : " " + error.Hint)),
            ];
            JsonNode? diffNode = JsonNode.Parse(batch.ToJson(_engine.Registry))!["diff"];
            changes = diffNode is JsonArray { Count: > 0 } ? "The last batch changed:\n" + Shorten(ScenarioJson.Write(diffNode)) + "\n" : string.Empty;
        }

        return new StepFailure(step, operations, messages, diff + changes);
    }

    private JsonNode? Do(ScenarioStep step, JsonObject body)
    {
        string at = step.Place;
        switch (step.Kind)
        {
            case ScenarioStepKind.Start:
                return Start(body);
            case ScenarioStepKind.Describe:
                return Describe(body, at);
            case ScenarioStepKind.Apply:
                return Apply(body, at);
            case ScenarioStepKind.Build:
                (Presentation made, BuildReport report) = Build(body["outline"], at + "/outline", new BuildOptions { Layout = ScenarioFonts.Layout, Capacity = new LayoutCapacityEstimator(), ResolveImage = ScenarioImages.Read });
                _deck?.Dispose();
                _deck = made;
                _checkpoints.Clear();
                return JsonNode.Parse(report.ToJson());
            case ScenarioStepKind.Lint:
                return Read(Lint(body["rules"] is { } rules ? [.. Texts(rules, at + "/rules")] : null, body, at));
            case ScenarioStepKind.Fix:
                return Fix(body, at);
            case ScenarioStepKind.Render:
                return Render(body, at);
            case ScenarioStepKind.Checkpoint:
                string name = ScenarioJson.Text(body["name"], at + "/name");
                HistoryCheckpoint checkpoint = History().Checkpoint(name);
                _checkpoints[name] = DeckState.Of(Deck);
                return new JsonObject { ["name"] = checkpoint.Name, ["version"] = checkpoint.Version };
            case ScenarioStepKind.Undo:
                return Undo(body, at);
            case ScenarioStepKind.Redo:
                return HistoryResult(History().Redo() is null ? throw new StepFailedException("There is nothing to redo.") : 1);
            default:
                return Reopen();
        }
    }

    private JsonNode? Start(JsonObject body)
    {
        string[] kinds = [.. body.Select(static member => member.Key).Where(static name => name != "note")];
        if (kinds.Length != 1)
        {
            throw new ScenarioFormatException("/start", "The start is exactly one of empty, outline and deck.");
        }

        var create = new CreateOptions { TimeProvider = _clock, IdSeed = new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]), EnableHistory = true };
        switch (kinds[0])
        {
            case "empty":
                ScenarioJson.OnlyMembers(ScenarioJson.Object(body["empty"], "/start/empty"), "/start/empty", []);
                _deck = Presentation.Create(create);
                return new JsonObject();
            case "deck":
                Load(ScenarioDecks.Create(ScenarioJson.Text(body["deck"], "/start/deck"), create));
                return new JsonObject();
            default:
                (Presentation deck, BuildReport report) = Build(body["outline"], "/start/outline", new BuildOptions { Layout = ScenarioFonts.Layout, Linter = _linter, ResolveImage = ScenarioImages.Read });

                // A built deck has no history of its own; an agent opens the file that it got.
                using (deck)
                {
                    _ = Load(deck);
                }

                return JsonNode.Parse(report.ToJson());
        }
    }

    private static (Presentation Deck, BuildReport Report) Build(JsonNode? json, string at, BuildOptions options)
    {
        DeckOutline outline;
        try
        {
            outline = DeckOutline.FromJson(ScenarioJson.Object(json, at).ToJsonString());
        }
        catch (JsonException exception)
        {
            throw new ScenarioFormatException(at + exception.Path?.TrimStart('$'), exception.Message);
        }

        DeckBuildResult built = DeckBuilder.Build(outline, options);
        return built.Presentation is { } deck ? (deck, built.Report) : throw new StepFailedException("The outline was not built: " + string.Join("; ", built.Report.Errors));
    }

    private JsonNode? Describe(JsonObject body, string at)
    {
        DetailLevel detail = DetailLevel.Content;
        if (body["detail"] is { } level && !Enum.TryParse(ScenarioJson.Text(level, at + "/detail"), ignoreCase: true, out detail))
        {
            throw new ScenarioFormatException(at + "/detail", "Use one of outline, content, layout, style and full.");
        }

        var options = new DescribeOptions(detail, Scope(body, at), IncludeHidden: body["includeHidden"] is { } hidden && ScenarioJson.Flag(hidden, at + "/includeHidden"))
        {
            Layout = detail >= DetailLevel.Layout ? new RenderingLayoutProvider(_measurement) : null,
            MaxTokens = body["maxTokens"] is { } tokens ? ScenarioJson.Integer(tokens, at + "/maxTokens") : null,
        };
        return JsonNode.Parse(Deck.Describe(options).ToJson());
    }

    private JsonNode? Apply(JsonObject body, string at)
    {
        var request = new JsonObject { ["ops"] = ScenarioJson.Array(body["ops"], at + "/ops").DeepClone() };
        foreach (string option in (string[])["atomic", "dryRun", "ifMatchVersion", "lint"])
        {
            if (body[option] is { } value)
            {
                request[option] = value.DeepClone();
            }
        }

        string status = body["status"] is { } wanted ? ScenarioJson.Text(wanted, at + "/status") : "applied";
        ApplyResult result = Send(request);
        var json = JsonNode.Parse(result.ToJson(_engine.Registry));
        return json!["status"]!.GetValue<string>() == status
            ? json
            : throw new StepFailedException("The batch was " + json["status"] + ", but " + status + " was expected.");
    }

    // Applies a request as a host does: it reads the JSON and adds its own services, which a request cannot carry.
    private ApplyResult Send(JsonObject request)
    {
        string json = request.ToJsonString();
        RequestReadResult read = RequestReader.Read(json, _engine.Registry);
        LastOperations = request["ops"]!.AsArray();
        LastRequestErrors = read.Errors;
        _lastBatch = read.Request is { } parsed
            ? _engine.Apply(Deck, parsed.Operations, parsed.Options with { Layout = ScenarioFonts.Layout, Resources = ScenarioImages.Resolver })
            : _engine.ApplyJson(Deck, json);
        return _lastBatch;
    }

    private LintReport Lint(string[]? rules, JsonObject body, string at)
    {
        var options = new LintOptions { Scope = Scope(body, at), TargetFormats = TargetFormats(body, at), TimeProvider = _clock };
        foreach (string rule in rules ?? [])
        {
            options = options.WithRule(rule, new LintRuleSettings { Enabled = true });
        }

        if (body["thresholds"] is { } thresholds)
        {
            foreach ((string rule, JsonNode? values) in ScenarioJson.Object(thresholds, at + "/thresholds"))
            {
                var settings = new LintRuleSettings
                {
                    Enabled = true,
                    Thresholds = ScenarioJson.Object(values, at + "/thresholds/" + rule).ToDictionary(static value => value.Key, value => (value.Value?.GetValue<double>()).GetValueOrDefault(), StringComparer.Ordinal),
                };
                options = options.WithRule(rule, settings);
            }
        }

        LintReport report = _linter.Lint(Deck, options with { OnlyEnabledRules = rules is not null });

        // A rule that could not run must not look like a deck without findings.
        LintNote[] failed = [.. report.Notes.Where(note => note.Kind == LintNoteKind.RuleFailed || rules is not null)];
        return failed.Length == 0 ? report : throw new StepFailedException("Not everything was checked: " + string.Join("; ", failed.Select(static note => note.RuleId + ": " + note.Message)));
    }

    private JsonObject Fix(JsonObject body, string at)
    {
        string rule = ScenarioJson.Text(body["rule"], at + "/rule");
        int rounds = body["rounds"] is { } given ? ScenarioJson.Integer(given, at + "/rounds") : 1;
        var applied = new JsonArray();
        JsonObject[] findings = Findings(rule, body, at);
        if (findings.Length == 0)
        {
            throw new StepFailedException("The rule " + rule + " finds nothing, so there is nothing to fix.");
        }

        int first = findings.Length;
        for (int round = 0; round < rounds && findings.Length > 0; round++)
        {
            // From the last finding to the first, so that no fix moves what an earlier finding addresses (LintReport.Findings).
            var ops = new JsonArray();
            foreach (JsonObject finding in findings.Reverse())
            {
                if (finding["suggestedOps"] is not JsonArray { Count: > 0 } suggested)
                {
                    throw new StepFailedException("The finding suggests no operation: " + Say(finding));
                }

                foreach (JsonNode? operation in suggested)
                {
                    applied.Add(operation!.DeepClone());
                    ops.Add(operation.DeepClone());
                }
            }

            if (!Send(new JsonObject { ["ops"] = ops, ["lint"] = false }).Succeeded)
            {
                throw new StepFailedException("The suggested operations of " + rule + " do not apply: " + ops.ToJsonString(ScenarioJson.Compact));
            }

            findings = Findings(rule, body, at);
        }

        return findings.Length == 0
            ? new JsonObject { ["findings"] = first, ["ops"] = applied }
            : throw new StepFailedException(
                "The suggested operations of " + rule + " leave " + findings.Length.ToString(CultureInfo.InvariantCulture) + " of " + first.ToString(CultureInfo.InvariantCulture) + " findings: "
                + string.Join("; ", findings.Select(Say)) + ". Applied: " + applied.ToJsonString(ScenarioJson.Compact));
    }

    private static string Say(JsonObject finding)
    {
        return finding["ref"] + ": " + finding["message"];
    }

    // The findings of one rule as an agent reads them: from lint, or from checkBrandKit when the step has a brand kit.
    private JsonObject[] Findings(string rule, JsonObject body, string at)
    {
        JsonNode? report;
        if (body["brandKit"] is { } kit)
        {
            if ((body.ContainsKey("scope") ? "scope" : body.ContainsKey("thresholds") ? "thresholds" : body.ContainsKey("targetFormats") ? "targetFormats" : null) is { } member)
            {
                throw new ScenarioFormatException(at + "/" + member, "checkBrandKit has no " + member + "; leave it out of a step with a brand kit.");
            }

            CheckBrandKitResult result = CheckBrandKitTool.Run(Deck, JsonElement.Parse(ScenarioJson.Object(kit, at + "/brandKit").ToJsonString()));
            report = JsonNode.Parse(result.Report ?? throw new ScenarioFormatException(at + "/brandKit" + result.JsonPointer?["/kit".Length..], result.ErrorMessage!));
        }
        else
        {
            report = Read(Lint([rule], body, at));
        }

        return [.. report!["findings"]!.AsArray().Select(static finding => finding!.AsObject()).Where(finding => finding["ruleId"]!.GetValue<string>() == rule)];
    }

    private JsonObject Render(JsonObject body, string at)
    {
        ElementRef reference = Ref(body["slide"], at + "/slide");
        if (!RefResolver.Default.TryResolve(Deck, reference, out object? node, out RefError? error) || node is not Slide slide)
        {
            throw new StepFailedException(error is null ? reference + " is not a slide." : error.ToString()!);
        }

        VisionImage image = slide.RenderForVision(new VisionRenderOptions
        {
            Marks = body["marks"] is not { } marks || ScenarioJson.Flag(marks, at + "/marks"),
            Crop = body["crop"] is { } crop ? Ref(crop, at + "/crop") : null,
            MaxLongEdge = 640,
            Render = new RenderOptions { Fonts = ScenarioFonts.Options },
        });
        var result = new JsonObject
        {
            ["width"] = image.Width,
            ["height"] = image.Height,
            ["mediaType"] = image.MediaType,
            ["deckVersion"] = image.DeckVersion,
            ["marks"] = JsonNode.Parse(image.Marks.ToJson()),
        };
        if (body["compareTo"] is { } other)
        {
            string name = ScenarioJson.Text(other, at + "/compareTo");
            VisionDiff diff = (_images.TryGetValue(name, out VisionImage? before) ? before : throw new ScenarioFormatException(at + "/compareTo", "No earlier step keeps an image as '" + name + "'.")).RenderDiff(image);
            result["changedPixels"] = diff.ChangedPixels;
            result["changedRefs"] = new JsonArray([.. diff.ChangedRefs.Select(static changed => JsonValue.Create(changed.ToString()))]);
        }

        if (body["keepAs"] is { } keep)
        {
            _images[ScenarioJson.Text(keep, at + "/keepAs")] = image;
        }

        return result;
    }

    private JsonObject Undo(JsonObject body, string at)
    {
        if (body["to"] is not { } to)
        {
            return HistoryResult(History().Undo() is null ? throw new StepFailedException("There is nothing to undo.") : 1);
        }

        string name = ScenarioJson.Text(to, at + "/to");
        if (!_checkpoints.TryGetValue(name, out DeckState? before))
        {
            throw new ScenarioFormatException(at + "/to", "No earlier step makes the checkpoint '" + name + "'.");
        }

        int undone = History().UndoTo(name);
        var after = DeckState.Of(Deck);
        if (before.View != after.View)
        {
            throw new StepFailedException("The deck is not as it was at the checkpoint '" + name + "'.") { Diff = Shorten(UnifiedDiff.Create(before.View, after.View, "checkpoint", "after undo")) };
        }

        return DeckState.FirstDifference(before.File, after.File) is { } difference
            ? throw new StepFailedException("The views are equal, but the saved file differs from that of the checkpoint '" + name + "'.") { Diff = Shorten(difference) }
            : HistoryResult(undone);
    }

    private JsonObject HistoryResult(int batches)
    {
        PresentationHistory history = History();
        return new JsonObject { ["batches"] = batches, ["version"] = Deck.Version, ["canUndo"] = history.CanUndo, ["canRedo"] = history.CanRedo };
    }

    private PresentationHistory History()
    {
        return Deck.History ?? throw new InvalidOperationException("The deck has no history.");
    }

    private JsonObject Reopen()
    {
        Presentation before = Deck;
        int bytes = Load(before);
        before.Dispose();
        _checkpoints.Clear();
        return new JsonObject { ["bytes"] = bytes };
    }

    private int Load(Presentation deck)
    {
        byte[] file = ScenarioDecks.Save(deck);
        Load(file);
        return file.Length;
    }

    private void Load(byte[] file)
    {
        _deck = Presentation.Load(file, new LoadOptions { TimeProvider = _clock, IdSeed = new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]), EnableHistory = true });
    }

    private JsonNode? Read(LintReport report)
    {
        return JsonNode.Parse(report.ToJson(_engine.Registry));
    }

    private static ElementRef[]? Scope(JsonObject body, string at)
    {
        return body["scope"] is { } scope ? [.. ScenarioJson.Array(scope, at + "/scope").Select(item => Ref(item, at + "/scope"))] : null;
    }

    private static DocumentFormat[]? TargetFormats(JsonObject body, string at)
    {
        at += "/targetFormats";
        return body["targetFormats"] is { } formats
            ? [.. Texts(formats, at).Select(name => Enum.GetValues<DocumentFormat>().Where(format => JsonNamingPolicy.CamelCase.ConvertName(format.ToString()) == name).Select(static format => (DocumentFormat?)format).FirstOrDefault()
                ?? throw new ScenarioFormatException(at, "'" + name + "' is not a document format."))]
            : null;
    }

    private static IEnumerable<string> Texts(JsonNode node, string pointer)
    {
        return ScenarioJson.Array(node, pointer).Select(item => ScenarioJson.Text(item, pointer));
    }

    private static ElementRef Ref(JsonNode? node, string pointer)
    {
        string text = ScenarioJson.Text(node, pointer);
        return ElementRef.TryParse(text, out ElementRef? reference, out _) ? reference : throw new ScenarioFormatException(pointer, "'" + text + "' is not a ref.");
    }

    // The library did not do what the step needs.
    private sealed class StepFailedException(string message) : Exception(message)
    {
        public string Diff { get; init; } = string.Empty;
    }

    // What an undo has to bring back: everything a view shows, and the content of the file.
    private sealed record DeckState(string View, byte[] File)
    {
        internal static DeckState Of(Presentation deck)
        {
            JsonObject view = JsonNode.Parse(deck.Describe(new DescribeOptions(DetailLevel.Full, IncludeHidden: true)).ToJson())!.AsObject();
            _ = view.Remove("version") && view.Remove("etag");
            return new DeckState(ScenarioJson.Write(view), ScenarioDecks.Save(deck));
        }

        // The first part, in the order of names, that only one file has or that differs.
        internal static string? FirstDifference(byte[] before, byte[] after)
        {
            SortedDictionary<string, string> left = Parts(before);
            SortedDictionary<string, string> right = Parts(after);
            string? name = left.Keys.Union(right.Keys).Order(StringComparer.Ordinal).FirstOrDefault(key => left.GetValueOrDefault(key) != right.GetValueOrDefault(key));
            return name is null
                ? null
                : UnifiedDiff.Create(left.GetValueOrDefault(name) ?? string.Empty, right.GetValueOrDefault(name) ?? string.Empty, name + " at the checkpoint", name + " after undo");
        }

        // The parts in canonical form: a slide that was never changed is saved as it was loaded, and one that was changed and undone is written again, with the same content.
        private static SortedDictionary<string, string> Parts(byte[] file)
        {
            var parts = new SortedDictionary<string, string>(StringComparer.Ordinal);
            using var archive = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                using Stream stream = entry.Open();
                if (Path.GetExtension(entry.FullName) is ".xml" or ".rels")
                {
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    parts.Add(entry.FullName, CanonicalXmlWriter.Write(reader.ReadToEnd()));
                }
                else
                {
                    parts.Add(entry.FullName, Convert.ToHexStringLower(SHA256.HashData(stream)));
                }
            }

            return parts;
        }
    }
}
