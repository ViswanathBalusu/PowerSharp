// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Shows what a deck holds that nobody sees on its slides, masks personal data and removes the rest (docs/guides/inspect-and-sanitize.md).

using PowerSharp;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Inspection;
using PowerSharp.Privacy;
using PowerSharp.Sanitization;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-sample-").FullName;
using var deck = Presentation.Create();
deck.Properties.Core.Creator = "Alex Example";
_ = new OperationEngine(OperationRegistry.Core).ApplyJson(deck, """
    {"ops":[
      {"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"Contact"},"as":"new"},
      {"op":"addShape","parent":"$new","kind":"textBox","bounds":{"x":"1in","y":"2in","width":"5in","height":"1in"},"text":"Write to alex@example.com"},
      {"op":"addShape","parent":"$new","kind":"textBox","bounds":{"x":"1in","y":"4in","width":"5in","height":"1in"},"text":"Customer C-104711"},
      {"op":"setNotes","slide":"$new","text":"The price is not agreed yet."}
    ]}
    """, limits: null, actor: "Alex Example");

// 1. Look. The report names places and numbers, never what it found there.
InspectionReport report = deck.Inspect();
foreach (InspectionFinding finding in report.Findings)
{
    Console.WriteLine($"{finding.Category}: {finding.Count}, removed by {finding.SanitizeCategory}");
}

// 2. Mask personal data in the text. Find is the dry run.
var redaction = new RedactionOptions { Patterns = [new PiiPattern("customerNumber", @"\bC-\d{6}\b")] };
PiiReport found = Redactor.Find(deck, redaction);
Console.WriteLine($"personal data: {found.Count}");
PiiReport masked = Redactor.Redact(deck, redaction);
Console.WriteLine($"masked: {masked.IsRedacted}, saved file searched: {masked.IsVerified}, clean: {masked.IsClean}");

// 3. Remove what the slides do not show.
var options = new SanitizeOptions { Categories = [.. report.Findings.Select(static finding => finding.SanitizeCategory).Distinct()] };
SanitizeResult result = deck.Sanitize(options);
foreach (SanitizeRemoval removal in result.Removals)
{
    Console.WriteLine($"removed: {removal.Category}");
}

foreach (SanitizeRemainder rest in result.NotRemoved)
{
    Console.WriteLine($"left: {rest.Category}, {rest.Reason}");
}

Console.WriteLine("findings now: " + deck.Inspect(new InspectionOptions { Categories = report.InspectedCategories }).Count);
deck.Save(Path.Combine(folder, "contact.pptx"));
if (args.Length == 0)
{
    Directory.Delete(folder, recursive: true);
}
