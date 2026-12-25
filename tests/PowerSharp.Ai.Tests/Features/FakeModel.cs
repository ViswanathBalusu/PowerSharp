// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using PowerSharp.Ai.TestKit;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Ai.Tests.Features;

/// <summary>Decks and answers for the tests of the features that call a model.</summary>
internal static partial class FakeModel
{
    /// <summary>Makes a client that translates: it answers each call with all of its segments, and every text in its marks changed by a function.</summary>
    public static ScriptedChatClient Translator(Func<string, string> translate, int calls = 1)
    {
        var script = new ChatScript();
        for (int i = 0; i < calls; i++)
        {
            _ = script.Turn(turn => turn.Respond(request => new ChatResponse(new ChatMessage(ChatRole.Assistant, Translate(request, translate))) { ModelId = "translator-1" }));
        }

        return script.CreateClient();
    }

    /// <summary>Answers a call for a translation.</summary>
    public static string Translate(RecordedChatRequest request, Func<string, string> translate)
    {
        IEnumerable<Dictionary<string, object>> segments = Lines().Matches(request.Messages[1].Text).Select(line => new Dictionary<string, object>
        {
            ["id"] = int.Parse(line.Groups["id"].ValueSpan, System.Globalization.CultureInfo.InvariantCulture),
            ["text"] = Runs().Replace(line.Groups["text"].Value, run => run.Groups["open"].Value + translate(run.Groups["text"].Value) + "</r>"),
        });
        return JsonSerializer.Serialize(new Dictionary<string, object> { ["segments"] = segments });
    }

    /// <summary>Makes a deck with empty slides.</summary>
    public static Presentation Deck(int slides = 1)
    {
        var deck = Presentation.Create();
        for (int i = 0; i < slides; i++)
        {
            _ = deck.Slides.Add(deck.Layouts[^1]);
        }

        return deck;
    }

    /// <summary>Adds a text box.</summary>
    public static AutoShape AddText(this Slide slide, string text, double x = 1, double y = 1, double width = 4, double height = 1)
    {
        return slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(x), Length.FromInches(y), Length.FromInches(width), Length.FromInches(height)), text);
    }

    [GeneratedRegex("^(?:Segments:\n)?(?:<document_content>)?(?<id>[0-9]+): (?<text>.*?)(?:</document_content>)?$", RegexOptions.Multiline | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Lines();

    [GeneratedRegex("(?<open><r id=\"[0-9]+\">)(?<text>.*?)</r>", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Runs();
}
