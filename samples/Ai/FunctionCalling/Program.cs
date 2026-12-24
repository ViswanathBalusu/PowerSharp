// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A model builds a deck with the tools of PowerSharp.Ai (docs/guides/ai-tools.md). The model is a list of answers here; everything else is what a program with a real one does.

using System.Globalization;
using FunctionCalling;
using Microsoft.Extensions.AI;
using PowerSharp;
using PowerSharp.Ai;

const string Outline = """
    {
      "outline": {
        "title": "Plan for spring",
        "slides": [
          { "kind": "title", "title": "Plan for spring" },
          { "kind": "bullets", "title": "Goals", "bullets": [{ "text": "Open the second shop" }, { "text": "Train four people" }] },
          { "kind": "bullets", "title": "Old notes", "bullets": [{ "text": "To be removed" }] }
        ]
      }
    }
    """;

// 1. A session holds the decks that the model works on.
using var session = new PresentationSession(new PresentationSessionOptions { MaxOpenDecks = 2 });
using IDisposable commits = session.Subscribe(static commit => Console.WriteLine(Line($"{commit.Kind} by {commit.Origin ?? "the program"}")));

// 2. The tools of the session. What deletes something asks first, and a result has at most 4,000 tokens.
var toolset = new ToolsetOptions { Session = session, Approval = new KeepTheTitle(), Origin = "sample", MaxResultTokens = 4_000 };
var options = new ChatOptions { Tools = [.. PowerSharpTools.Create(toolset)] };

// 3. The model asks for the tools; the client calls them.
using var client = new FunctionInvokingClient(new PlannedModel(
    ("build_from_outline", Outline),
    ("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#1"]}]}"""),
    ("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#3"]}]}"""),
    ("lint_presentation", "{}"),
    (null, "The deck has a title and your two goals.")));
ChatResponse answer = await client.GetResponseAsync("Make a deck from the outline of our spring plan, without the old notes.", options);
Console.WriteLine("answer: " + answer.Text);

// 4. The program saves the deck itself, so the model needs no access to files.
OpenDeckInfo open = session.GetDecks()[0];
IReadOnlyList<string?> titles = await session.ReadAsync(open.Deck, static presentation => presentation.Slides.Select(static slide => slide.GetTitle()).ToArray());
Console.WriteLine("slides: " + string.Join(", ", titles));

using var file = new MemoryStream();
await session.SaveAsync(open.Deck, file, DocumentFormat.Pptx);
Console.WriteLine(Line($"saved: {file.Length > 0}"));

static string Line(FormattableString text)
{
    return text.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Decides instead of a person: the first slide stays. A program with a window shows <see cref="ApprovalRequest.Summary"/> and waits for the answer.</summary>
internal sealed class KeepTheTitle : IApprovalHandler
{
    public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        bool keepsTitle = !request.Arguments.ToString().Contains("slide#1", StringComparison.Ordinal);
        Console.WriteLine($"asked: {request.Tool} ({string.Join(", ", request.DestructiveOperations)}), approved {keepsTitle}");
        return ValueTask.FromResult(new ApprovalDecision(keepsTitle, keepsTitle ? null : "The title slide stays."));
    }
}
