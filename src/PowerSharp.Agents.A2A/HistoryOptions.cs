// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents.A2A;

/// <summary>How much of the past an answer has, and which other tasks the agent hears of (FR-AGT-266).</summary>
internal static class HistoryOptions
{
    /// <summary>The most tasks that a message can refer to. Those after them are ignored.</summary>
    internal const int MaxReferences = 5;

    private const string Name = "referenced task";

    /// <summary>Takes the newest messages.</summary>
    /// <param name="messages">All messages, the oldest first.</param>
    /// <param name="length">How many the client wants at most: none for 0, and all for <see langword="null"/>.</param>
    /// <returns>The messages, or <see langword="null"/> when the client wants none: then the member is not there at all.</returns>
    internal static IReadOnlyList<WireMessage>? Limit(IReadOnlyList<WireMessage> messages, int? length)
    {
        return length switch
        {
            0 => null,
            { } most when most < messages.Count => [.. messages.Skip(messages.Count - most)],
            _ => messages,
        };
    }

    /// <summary>
    /// Tells the agent what the tasks were about that a message refers to: the request and the last answer. The host gives it to the model as data. An ID that names no task of the
    /// principal is passed over without a word, because an error would tell that somebody else has it.
    /// </summary>
    internal static async ValueTask<IReadOnlyList<ClientContextEntry>> DescribeAsync(
        AgentHost host, TaskCatalog tasks, Principal principal, IReadOnlyList<string> references, CancellationToken cancellationToken)
    {
        A2ATask[] known = [.. references.Distinct(StringComparer.Ordinal).Select(id => tasks.Find(principal, id)).Where(task => task?.Run is not null).Take(MaxReferences)!];
        var entries = new List<ClientContextEntry>();

        // A character is at most three bytes of UTF-8, and the host counts the descriptions, too.
        int most = known.Length == 0 ? 0 : Math.Max(0, (host.Options.Limits.MaxClientContextBytes / known.Length / 3) - 100) / 2;
        foreach (A2ATask task in known)
        {
            IReadOnlyList<ThreadMessage> messages = await TaskMapper.ReadThreadAsync(host, principal, task, cancellationToken).ConfigureAwait(false);
            string? request = messages.OfType<UserMessage>().FirstOrDefault(message => message.RunId == task.Id)?.Text;
            string? answer = MessageMapper.FindLast(task, messages)?.Text;
            if (most > 0 && request is not null)
            {
                entries.Add(new ClientContextEntry(Name + " " + task.Id, "Request: " + Cut(request, most) + (answer is null ? string.Empty : "\nAnswer: " + Cut(answer, most))));
            }
        }

        return entries;
    }

    private static string Cut(string text, int most)
    {
        if (text.Length <= most)
        {
            return text;
        }

        // Both halves of a character stay together.
        return text[..(char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)];
    }
}
