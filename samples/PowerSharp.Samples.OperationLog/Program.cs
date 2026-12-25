// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Records what is done to a deck, writes the log as JSON Lines, and replays it on another deck.

using System.Globalization;
using PowerSharp;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;

using var deck = Presentation.Create(new CreateOptions { EnableOperationLog = true });
var engine = new OperationEngine(OperationRegistry.Core);

string batch = """{ "ops": [ { "op": "addSlide", "layout": { "hint": "title" }, "placeholders": { "title": "Plan", "subtitle": "Draft" } } ] }""";
ApplyResult applied = engine.ApplyJson(deck, batch, null, "planning-agent");
Console.WriteLine($"apply: {applied.Status}");

foreach (OperationLogEntry entry in deck.OperationLog)
{
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"entry {entry.Sequence} by {entry.Actor}: version {entry.VersionBefore} to {entry.VersionAfter}"));
}

// One JSON object on each line. Keep the text where you keep your audit records.
string lines = OperationLogJsonl.ToText(deck.OperationLog);

using var copy = Presentation.Create();
ReplayResult replayed = copy.Replay(OperationLogJsonl.Parse(lines));
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"replay: {replayed.Applied.Count} applied, {replayed.Conflicts.Count} conflicts, {copy.Slides.Count} slides"));

// The deck has changed, so the versions of the log no longer fit: nothing is applied.
ReplayResult again = copy.Replay(OperationLogJsonl.Parse(lines));
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"replay again: {again.Applied.Count} applied, {again.Conflicts.Count} conflicts"));
