// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Agents.AgUi;

/// <summary>What a request means for the thread on the server.</summary>
/// <param name="Position">Where the thread goes back to, or <see langword="null"/> when the client has all of it.</param>
/// <param name="News">The new messages of the person, the oldest first.</param>
/// <param name="Results">What the client answers to calls that wait for it.</param>
internal sealed record Reconciliation(ThreadPosition? Position, IReadOnlyList<InputMessage> News, IReadOnlyList<ClientToolResult> Results);

/// <summary>
/// Compares the messages of a request with the thread on the server, which is the history whatever a client sends (spec 41 section 6.2, FR-AGT-205). Only IDs are compared, and
/// only what a person says after the common beginning is taken over, and results for calls that wait for the client.
/// </summary>
internal static class ThreadReconciler
{
    /// <summary>Finds the longest common beginning and the new messages after it.</summary>
    internal static Reconciliation Reconcile(IReadOnlyList<ThreadMessage> stored, IReadOnlyList<InputMessage> sent)
    {
        ThreadMessage[] present = [.. Visible(stored)];
        int common = 0;
        while (common < present.Length && common < sent.Count && present[common].Id == sent[common].Id)
        {
            common++;
        }

        InputMessage[] news = [.. sent.Skip(common).Where(message => message.Role == InputRole.User && HasContent(message))];
        ThreadPosition? position = common == present.Length ? null : common == 0 ? ThreadPosition.Beginning : new ThreadPosition(present[common - 1].Id);
        return new Reconciliation(position, news, ClientToolMapping.FindResults(stored, present.AsSpan(0, common), sent.Skip(common)));
    }

    /// <summary>Tells whether a request that answers a question also says something new, which would be two things at once.</summary>
    internal static bool HasNews(IReadOnlyList<ThreadMessage> stored, IReadOnlyList<InputMessage> sent)
    {
        // What the thread has anywhere is not new, also when the client left something out before it.
        var ids = new HashSet<string>(stored.Select(message => message.Id), StringComparer.Ordinal);
        return sent.Any(message => message.Role == InputRole.User && !ids.Contains(message.Id));
    }

    /// <summary>Tells whether a client that sent these messages has the thread as it is.</summary>
    internal static bool IsSame(IReadOnlyList<ThreadMessage> stored, IReadOnlyList<InputMessage> sent)
    {
        return Visible(stored).Select(message => message.Id).SequenceEqual(sent.Select(message => message.Id), StringComparer.Ordinal);
    }

    /// <summary>Gets the messages of a thread that a client sees.</summary>
    internal static IEnumerable<ThreadMessage> Visible(IEnumerable<ThreadMessage> messages)
    {
        return messages.Where(message => !message.IsDetached && message is not InteractionMessage);
    }

    private static bool HasContent(InputMessage message)
    {
        return message.Content.Any(part => part is UploadInput || (part is TextInput text && !string.IsNullOrWhiteSpace(text.Text)));
    }
}
