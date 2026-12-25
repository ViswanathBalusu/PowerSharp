// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// What a person does with the deck agent, without a browser and without a model: ask for a deck, watch it being built, decline a change that deletes a slide,
// undo and download. The web app of apps/web does the same over the agent server.

using System.Text.Json;
using DeckAgent;
using PowerSharp;
using PowerSharp.Agents;

const string Outline = """
    {
      "outline": {
        "title": "Plan for spring",
        "slides": [
          { "kind": "title", "title": "Plan for spring" },
          { "kind": "bullets", "title": "Goals", "bullets": [{ "text": "Open the second shop" }] }
        ]
      }
    }
    """;

using var model = new PlannedModel(
    ("build_from_outline", Outline),
    (null, "The deck has a title and your goal."),
    ("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}"""),
    (null, "The goals stay."));
await using var host = new AgentHost(new AgentHostOptions { ChatClientFactory = _ => model });

// The application makes the principal from its signed-in user.
var person = new Principal("sample-user");
WorkspaceInfo workspace = await host.Workspaces.CreateAsync(person, "Plan");
ThreadInfo thread = await host.Threads.CreateAsync(person, workspace.Id);

await AskAsync("Make a short deck about our plan for spring.");
await AskAsync("Delete the slide with the goals.");

WorkspaceInfo now = await host.Workspaces.GetAsync(person, workspace.Id);
Console.WriteLine($"slides {now.SlideCount}");

await using (Stream download = await host.Workspaces.DownloadAsync(person, workspace.Id))
{
    using var deck = Presentation.Load(download);
    Console.WriteLine("downloaded: " + string.Join(", ", deck.Slides.Select(static slide => slide.GetTitle())));
}

_ = await host.UndoAsync(new UserHistoryEdit(person, workspace.Id, now.DeckVersion));
Console.WriteLine($"after undo: slides {(await host.Workspaces.GetAsync(person, workspace.Id)).SlideCount}");

// One request of the person. A run that needs a person ends with its questions; the answers resume it.
async Task AskAsync(string text)
{
    RunFinished run = await ShowAsync(host.StartRunAsync(new RunRequest(person, workspace.Id, thread.Id, [new TextInput(text)])));
    while (run.Interactions.Count > 0)
    {
        List<InteractionResponse> answers = [];
        foreach (Interaction question in run.Interactions)
        {
            // This person accepts the outline of a new deck and declines every other change that needs a yes.
            bool approved = question.Kind == InteractionKind.OutlineReview;
            Console.WriteLine($"asked: {question.Kind}, approved {approved}");
            answers.Add(new InteractionResponse(question.Id, InteractionStatus.Resolved, JsonElement.Parse(approved ? """{"approved":true}""" : """{"approved":false}""")));
        }

        run = await ShowAsync(host.ResumeRunAsync(new ResumeRequest(person, run.RunId, answers)));
    }
}

static async Task<RunFinished> ShowAsync(IAsyncEnumerable<AgentEvent> events)
{
    RunFinished? finished = null;
    await foreach (AgentEvent item in events)
    {
        switch (item)
        {
            case ToolCallResult result:
                Console.WriteLine($"tool {result.ToolName}, error {result.IsError}");
                break;
            case RunFinished done:
                Console.WriteLine($"run {done.Outcome}");
                finished = done;
                break;
            case RunFailed failed:
                throw new InvalidOperationException($"{failed.Code}: {failed.Message}");
        }
    }

    return finished ?? throw new InvalidOperationException("The run did not finish.");
}
