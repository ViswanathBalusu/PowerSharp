// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;

namespace PowerSharp.Ai;

/// <summary>What <see cref="RepairLoop"/> ends with.</summary>
/// <param name="Value">The answer, or <see langword="null"/> when no answer fits the schema or the budget is used up.</param>
/// <param name="Errors">What was wrong with the last answer; empty when there is a value, or when no call was made.</param>
internal sealed record StructuredAnswer(JsonElement? Value, IReadOnlyList<string> Errors);

/// <summary>Asks for an answer that fits a schema, and gives an answer that does not back to the model with its errors, a limited number of times (FR-AIS-070).</summary>
internal static class RepairLoop
{
    /// <summary>Asks for an answer whose schema says all.</summary>
    internal static Task<StructuredAnswer> RunAsync(
        AiFeatureOptions options, UsageMeter meter, IReadOnlyList<ChatMessage> messages, StructuredResponses responses, CancellationToken cancellationToken)
    {
        return RunAsync(options, meter, messages, responses, null, cancellationToken);
    }

    /// <summary>Asks.</summary>
    /// <param name="options">The options of the feature, which were validated.</param>
    /// <param name="meter">Counts the calls of the run.</param>
    /// <param name="messages">The messages, as <see cref="PromptTemplate.Render"/> makes them.</param>
    /// <param name="responses">The schema.</param>
    /// <param name="check">Finds what the schema cannot say in an answer that fits it, or <see langword="null"/>. Its errors go back to the model like those of the schema.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>The answer or the errors. <see cref="UsageMeter.Summary"/> says whether the budget ended the loop.</returns>
    internal static async Task<StructuredAnswer> RunAsync(
        AiFeatureOptions options,
        UsageMeter meter,
        IReadOnlyList<ChatMessage> messages,
        StructuredResponses responses,
        Func<JsonElement, IReadOnlyList<string>>? check,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<ChatMessage> asked = messages;
        IReadOnlyList<string> errors = [];
        for (int repairs = 0; repairs <= options.MaxRepairs; repairs++)
        {
            ChatResponse? response = await meter.CallAsync(options.Client!, asked, responses.CreateChatOptions(options), isRetry: repairs > 0, cancellationToken).ConfigureAwait(false);
            if (response is null)
            {
                break;
            }

            errors = responses.Read(response.Text, out JsonElement value);
            if (errors.Count == 0)
            {
                value = meter.Redaction.Restore(value);
            }

            if (errors.Count == 0 && check is not null)
            {
                errors = check(value);
            }

            if (errors.Count == 0)
            {
                return new StructuredAnswer(value, []);
            }

            // Only the last answer goes back: the ones before it had other errors and cost tokens. An error can repeat text of the document, so it is content.
            string found = PromptTemplate.Repair.Render([], [new("Errors", string.Join('\n', errors))])[1].Text;
            asked = [.. messages, new ChatMessage(ChatRole.Assistant, response.Text), new ChatMessage(ChatRole.User, PromptTemplate.Repair.Instructions + "\n\n" + found)];
        }

        return new StructuredAnswer(null, errors);
    }
}
