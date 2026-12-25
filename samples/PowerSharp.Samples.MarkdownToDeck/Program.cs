// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Makes a deck from a Markdown file, and checks and repairs what keeps people from reading it (docs/guides/markdown-to-deck.md and docs/guides/accessibility.md).

using PowerSharp;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Accessibility;
using PowerSharp.Import.Markdown;
using PowerSharp.Primitives.Resources;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Lint;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-sample-").FullName;
string source = Path.Combine(AppContext.BaseDirectory, "MarkdownToDeck", "plan.md");

// 1. Read the Markdown. Pictures come only from the folder of the document.
var options = new MarkdownImportOptions
{
    ResourceResolver = ResourceResolvers.FileSystem(new FileSystemResolverOptions([Path.GetDirectoryName(source)!])),
    Layout = RenderingLayoutServices.Default,
};
MarkdownImportResult result = MarkdownImporter.Import(File.ReadAllText(source), options: options);
foreach (MarkdownParseError error in result.Report.Errors)
{
    Console.WriteLine($"{error.Code} in line {error.Line}: {error.Message}");
}

foreach (MarkdownNote note in result.Report.Notes)
{
    Console.WriteLine($"line {note.Line}: {note.Message}");
}

using Presentation deck = result.Presentation!;
Console.WriteLine("slides: " + deck.Slides.Count);

// 2. Check the deck against WCAG 2.2, with the rules that need text layout.
using var measurement = new LayoutMeasurement();
LintRuleRegistry rules = new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement)).Build();
AccessibilityReport report = new AccessibilityReporter(rules).Create(deck);
File.WriteAllText(Path.Combine(folder, "accessibility.md"), report.ToMarkdown());
Console.WriteLine("criteria to look at: " + (report.Count(AccessibilityStatus.Fail) + report.Count(AccessibilityStatus.NeedsReview) > 0));

// 3. Repair what needs no judgment.
ApplyResult repaired = new OperationEngine(OperationRegistry.Core).Apply(
    deck,
    [new FixReadingOrderOperation(), new FixTableHeadersOperation(), new FixAltTextOperation(), new FixContrastOperation { Apply = true }],
    new ApplyOptions { Layout = RenderingLayoutServices.Default });
Console.WriteLine("repairs: " + repaired.Status);
foreach (OpError error in repaired.Errors)
{
    Console.WriteLine($"{error.Code}: {error.Message}");
}

deck.Save(Path.Combine(folder, "plan.pptx"));
if (args.Length == 0)
{
    Directory.Delete(folder, recursive: true);
}
