// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>A turn as it goes to the model.</summary>
/// <param name="Turn">The turn.</param>
/// <param name="IsShortened">Whether each result of a tool is replaced by one line of the host.</param>
internal readonly record struct ContextTurn(ConversationTurn Turn, bool IsShortened);

/// <summary>
/// Chooses what a model sees of a long conversation (spec 41 section 6.5, FR-AGT-506). Host code does it, by one rule: first the results of tools that are older than the
/// last three turns shrink to one line each, the oldest first; then the oldest turns go, except the first message of the person; and when even the last turn is too long, its
/// results shrink too. A conversation that fits is never touched, so its beginning stays the same and a prompt cache can use it.
/// </summary>
internal sealed class HistoryBudget(long maxTokens, ITokenEstimator tokens)
{
    /// <summary>The turns whose results stay whole as long as possible.</summary>
    internal const int WholeTurns = 3;

    private const int MaxRefs = 20;
    private const int TokensPerMessage = 8;

    /// <summary>About what a model counts for a slide image of the usual size.</summary>
    internal const int TokensPerImage = 1_500;

    private const int MaxDepth = 1_024;

    /// <summary>Chooses the turns.</summary>
    /// <param name="turns">All turns, the oldest first.</param>
    /// <param name="current">The turn with the message of the person that began the run, which always stays.</param>
    internal List<ContextTurn> Fit(IReadOnlyList<ConversationTurn> turns, ConversationTurn current)
    {
        long[] whole = new long[turns.Count];
        long[] shortened = new long[turns.Count];
        long total = 0;
        for (int i = 0; i < turns.Count; i++)
        {
            whole[i] = Count(turns[i], isShortened: false);
            shortened[i] = turns[i].Results.Count == 0 ? whole[i] : Count(turns[i], isShortened: true);
            total += whole[i];
        }

        bool[] isShortened = new bool[turns.Count];
        bool[] isDropped = new bool[turns.Count];
        int firstWhole = FirstOfLast(turns, WholeTurns);
        Shorten(0, firstWhole);
        int first = FirstMessage(turns);
        int last = turns.Any(turn => turn.Assistant is not null) ? FirstOfLast(turns, 1) : turns.Count;
        for (int i = 0; i < last && total > maxTokens; i++)
        {
            if (i != first && !ReferenceEquals(turns[i], current))
            {
                isDropped[i] = true;
                total -= isShortened[i] ? shortened[i] : whole[i];
            }
        }

        Shorten(firstWhole, turns.Count);
        var kept = new List<ContextTurn>();
        for (int i = 0; i < turns.Count; i++)
        {
            if (!isDropped[i])
            {
                kept.Add(new ContextTurn(turns[i], isShortened[i]));
            }
        }

        return kept;

        void Shorten(int from, int to)
        {
            for (int i = from; i < to && total > maxTokens; i++)
            {
                if (!isDropped[i] && shortened[i] < whole[i])
                {
                    isShortened[i] = true;
                    total += shortened[i] - whole[i];
                }
            }
        }
    }

    /// <summary>Gets the line that stands for a result: whether the call worked, and what it was about.</summary>
    internal static string Shorten(ToolResultMessage result)
    {
        List<string> refs = ReadRefs(result.Result);
        return ToolJson.Write(writer =>
        {
            writer.WriteString("status", result.IsError ? "error" : "ok");
            writer.WriteStartArray("refs");
            foreach (string item in refs)
            {
                writer.WriteStringValue(item);
            }

            writer.WriteEndArray();
            writer.WriteString("note", "The host left this result out to save space. Call the tool again when you need it.");
        });
    }

    // Finds the first turn of the last so many answers of the model.
    private static int FirstOfLast(IReadOnlyList<ConversationTurn> turns, int count)
    {
        int i = turns.Count;
        while (i > 0 && count > 0)
        {
            i--;
            count -= turns[i].Assistant is null ? 0 : 1;
        }

        return i;
    }

    private static int FirstMessage(IReadOnlyList<ConversationTurn> turns)
    {
        for (int i = 0; i < turns.Count; i++)
        {
            if (turns[i].User is not null)
            {
                return i;
            }
        }

        return -1;
    }

    private long Count(ConversationTurn turn, bool isShortened)
    {
        if (turn.User is { } user)
        {
            return TokensPerMessage + tokens.Count(user.Text);
        }

        long count = TokensPerMessage + tokens.Count(turn.Assistant!.Text);
        foreach (ThreadToolCall call in turn.Assistant.ToolCalls)
        {
            count += TokensPerMessage + tokens.Count(call.Name) + tokens.Count(call.Arguments);
        }

        foreach (ToolResultMessage result in turn.Results)
        {
            count += TokensPerMessage + tokens.Count(isShortened ? Shorten(result) : result.Result);
            count += isShortened || !turn.Images.TryGetValue(result.ToolCallId, out IReadOnlyList<Microsoft.Extensions.AI.DataContent>? images) ? 0 : images.Count * TokensPerImage;
        }

        return count;
    }

    // Takes the refs that a result of a PowerSharp tool names as such. Anything that has not the form of a ref is no ref, whatever its name.
    private static List<string> ReadRefs(string json)
    {
        var refs = new List<string>();
        try
        {
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json), new JsonReaderOptions { MaxDepth = MaxDepth });
            bool isRef = false;
            while (refs.Count < MaxRefs && reader.Read())
            {
                if (reader.TokenType == JsonTokenType.PropertyName)
                {
                    isRef = reader.ValueTextEquals("ref"u8) || reader.ValueTextEquals("slide"u8) || reader.ValueTextEquals("created"u8) || reader.ValueTextEquals("changed"u8);
                }
                else if (reader.TokenType == JsonTokenType.String && isRef && ElementRef.TryParse(reader.GetString(), out ElementRef? found) && !refs.Contains(found.ToString()))
                {
                    refs.Add(found.ToString());
                }
                else if (reader.TokenType is JsonTokenType.EndArray or JsonTokenType.StartObject)
                {
                    isRef = false;
                }
            }
        }
        catch (JsonException)
        {
            // A line without refs is good enough for a result that is no JSON.
        }

        return refs;
    }
}
