// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;

namespace PowerSharp.Agents.AgUi;

/// <summary>Makes interrupts of the questions of the host (FR-AGT-208), as the second table of spec 41 section 5.3 says.</summary>
internal static class InterruptMapper
{
    private const int MaxDepth = 1_024;

    internal static Interrupt Map(Interaction interaction)
    {
        // The host decides about a change by itself when it has the answer: the client does not execute the call that the question is about.
        bool isAboutCall = interaction.Kind is InteractionKind.Approval or InteractionKind.OutlineReview;
        string reason = interaction.Kind switch
        {
            InteractionKind.Input => "input_required",
            InteractionKind.Choice => "confirmation",
            _ => "tool_call",
        };

        // The host has one JSON form of a question for all doors. What is in the interrupt is taken from it.
        using var json = JsonDocument.Parse(interaction.ToJson(), new JsonDocumentOptions { MaxDepth = MaxDepth });
        JsonElement root = json.RootElement;
        return new Interrupt(
            interaction.Id,
            reason,
            interaction.Message ?? interaction.Title,
            isAboutCall ? interaction.ToolCallId : null,
            Member("responseSchema"),
            Member("expiresAt"),
            new InterruptMetadata(isAboutCall ? "server" : null, new InterruptDetails(Member("kind"), interaction.Title, Member("payload"))));

        RawJson Member(string name)
        {
            return new RawJson(Encoding.UTF8.GetBytes(root.GetProperty(name).GetRawText()));
        }
    }
}
