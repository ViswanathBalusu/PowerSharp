// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The loop of an agent, without a model: the operations are written here as a model would send them (docs/guides/agents.md).

using System.Globalization;
using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;

using var deck = Presentation.Create(new CreateOptions { EnableHistory = true });
var engine = new OperationEngine(OperationRegistry.Core);

// 1. Describe: what the deck holds, with a version that the next request names.
DeckView view = deck.Describe();
Console.WriteLine(Line($"describe: slides {deck.Slides.Count}, view matches deck {view.Version == deck.Version}"));

// 2. Apply with a guard: the request is rejected when the deck changed since it was described.
ApplyResult added = engine.ApplyJson(deck, Request(view.Version, """{"op":"addSlide","layout":{"name":"Title and Content"}}"""));
Console.WriteLine(Line($"apply addSlide: {added.Status}, slides {deck.Slides.Count}"));

Slide slide = deck.Slides[deck.Slides.Count - 1];
Shape title = slide.Shapes.Shapes.First(static shape => shape.Placeholder?.Type == PlaceholderType.Title);
string titleRef = ElementRef.Of(title).ToString();
string setTitle = "{\"op\":\"setText\",\"target\":\"" + titleRef + "\",\"text\":\"Quarterly results\"}";

ApplyResult stale = engine.ApplyJson(deck, Request(view.Version, setTitle));
Console.WriteLine($"apply with a stale version: {stale.Status}, {stale.Errors[0].Code}");

ApplyResult written = engine.ApplyJson(deck, Request(deck.Version, setTitle));
Console.WriteLine($"apply setText: {written.Status}, title '{slide.GetTitle()}'");

// A guard on one element: the text must still be what the agent read.
string overwrite = "{\"op\":\"setText\",\"target\":\"" + titleRef + "\",\"text\":\"Results\",\"expectText\":\"Something else\"}";
ApplyResult guarded = engine.ApplyJson(deck, Request(deck.Version, overwrite));
Console.WriteLine($"apply with a wrong expectText: {guarded.Status}, {guarded.Errors[0].Code}");

// 3. Lint: ask for the findings with the request. A dry run changes nothing.
ApplyResult linted = engine.ApplyJson(deck, "{\"dryRun\":true,\"lint\":true,\"ops\":[" + setTitle + "]}");
Console.WriteLine($"lint: report {(linted.Lint is null ? "missing" : "present")}");

// 4. Render for vision: an image with numbered marks that map back to refs.
VisionImage image = slide.RenderForVision(new VisionRenderOptions { Marks = true, MaxLongEdge = 640 });
Console.WriteLine(Line($"render: {image.MediaType}, long edge {Math.Max(image.Width, image.Height)}, has data {image.Data.Length > 0}"));

// 5. Undo: each applied request is one step.
_ = deck.History!.Undo();
Console.WriteLine($"undo: title '{slide.GetTitle()}'");

static string Request(long version, string operation)
{
    return "{\"ifMatchVersion\":" + version.ToString(CultureInfo.InvariantCulture) + ",\"ops\":[" + operation + "]}";
}

static string Line(FormattableString text)
{
    return text.ToString(CultureInfo.InvariantCulture);
}
