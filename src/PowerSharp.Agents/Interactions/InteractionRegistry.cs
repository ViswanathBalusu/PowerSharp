// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Agents;

/// <summary>What is wrong with an answer, for the person who gave it.</summary>
/// <param name="Pointer">Where, from the root of the answer.</param>
/// <param name="Detail">What, in words of the host.</param>
internal sealed record ResponseProblem(string Pointer, string Detail);

/// <summary>A question that the host is about to ask.</summary>
/// <param name="Kind">What is asked.</param>
/// <param name="Title">The title.</param>
/// <param name="Message">What the person should know, or <see langword="null"/>.</param>
/// <param name="ResponseSchema">The schema of the answer.</param>
/// <param name="Payload">What belongs to the kind.</param>
internal sealed record Question(InteractionKind Kind, string Title, string? Message, JsonElement ResponseSchema, InteractionPayload Payload)
{
    /// <summary>Gets what looks at an answer that matches the schema, or <see langword="null"/>. It is called without the lock of the workspace.</summary>
    internal Func<JsonElement, CancellationToken, ValueTask<ResponseProblem?>>? Check { get; init; }

    /// <summary>Gets what draws the pictures of the change that the question is about, or <see langword="null"/>. It has the lock of the workspace alone.</summary>
    internal Func<WorkspaceAccess, CancellationToken, ValueTask<ApprovalPreviews?>>? Preview { get; init; }
}

/// <summary>
/// The questions of one run (FR-AGT-131, FR-AGT-132, FR-AGT-133). Each of them ends exactly once: it is answered, its time is over, or the run is cancelled. Which of these comes
/// first is decided here under one lock, so an answer never counts after the end, and never twice.
/// </summary>
/// <param name="clock">The clock.</param>
/// <param name="onExpired">Is called when the time for an answer is over.</param>
internal sealed class InteractionRegistry(TimeProvider clock, Action onExpired) : IDisposable
{
    private readonly Lock _lock = new();
    private readonly List<Entry> _entries = [];
    private readonly Dictionary<string, int> _accepted = new(StringComparer.Ordinal);

    private enum Phase
    {
        Open,
        Answered,
        Cancelled,
        Expired,
    }

    /// <summary>Gets the questions that nobody has answered yet.</summary>
    internal IReadOnlyList<Interaction> GetOpen()
    {
        lock (_lock)
        {
            return [.. _entries.Where(entry => entry.Phase == Phase.Open).Select(entry => entry.Interaction)];
        }
    }

    /// <summary>Finds the pictures of an open question, or gives <see langword="null"/> when it has none or is not open.</summary>
    internal Interaction? FindOpen(string interactionId)
    {
        lock (_lock)
        {
            return _entries.Find(entry => entry.Phase == Phase.Open && entry.Interaction.Id == interactionId)?.Interaction;
        }
    }

    internal ApprovalPreviews? FindPreviews(string interactionId)
    {
        lock (_lock)
        {
            return _entries.Find(entry => entry.Interaction.Id == interactionId)?.Previews;
        }
    }

    /// <summary>Puts a question to the person.</summary>
    /// <returns>What gets the answer. It never ends when the run is cancelled or the time is over: the token of the run says so.</returns>
    internal Task<InteractionResponse> Open(Interaction interaction, Question question, ApprovalPreviews? previews, TimeSpan timeout)
    {
        var entry = new Entry(interaction, question) { Previews = previews };
        lock (_lock)
        {
            _entries.Add(entry);
            if (timeout != Timeout.InfiniteTimeSpan)
            {
                entry.Timer = clock.CreateTimer(_ => Expire(entry), null, timeout, Timeout.InfiniteTimeSpan);
            }
        }

        return entry.Answer.Task;
    }

    /// <summary>Finds the segment that began with exactly these answers.</summary>
    internal int? FindSegment(string digest)
    {
        lock (_lock)
        {
            return _accepted.TryGetValue(digest, out int segment) ? segment : null;
        }
    }

    /// <summary>Tells why answers come too late or name nothing: it returns only when there is nothing wrong with what they name.</summary>
    /// <exception cref="AgentHostException">See <see cref="CheckAsync"/>.</exception>
    internal void RequireOpen(IReadOnlyList<InteractionResponse> responses)
    {
        bool isExpired = false;
        lock (_lock)
        {
            _ = Match(responses, ref isExpired);
        }

        ThrowIfExpired(isExpired);
    }

    /// <summary>Checks answers before they are accepted. Nothing changes, whatever is wrong with them.</summary>
    /// <exception cref="AgentHostException">
    /// An answer names a question that is not open (<c>PSA4104</c>) or whose time is over (<c>PSA4105</c>), a question has no answer (<c>PSA4103</c>), or an answer does not match
    /// its schema (<c>PSA4106</c>).
    /// </exception>
    internal async ValueTask CheckAsync(IReadOnlyList<InteractionResponse> responses, CancellationToken cancellationToken)
    {
        Entry[] entries;
        bool isExpired = false;
        lock (_lock)
        {
            entries = Match(responses, ref isExpired);
        }

        ThrowIfExpired(isExpired);
        for (int i = 0; i < entries.Length; i++)
        {
            InteractionResponse response = responses[i];
            if (response.Status != InteractionStatus.Resolved)
            {
                continue;
            }

            string pointer = "/responses/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/payload";
            if (response.Payload is not { } payload)
            {
                throw HostErrors.InvalidResponse("An answer needs a payload.", pointer);
            }

            JsonSchemaValidationResult result = entries[i].Validator.Validate(payload);
            if (!result.IsValid)
            {
                throw HostErrors.InvalidResponse(result.Violations[0].Message, pointer + result.Violations[0].InstancePointer);
            }

            if (entries[i].Question.Check is { } check && await check(payload, cancellationToken).ConfigureAwait(false) is { } problem)
            {
                throw HostErrors.InvalidResponse(problem.Detail, pointer + problem.Pointer);
            }
        }
    }

    /// <summary>Accepts answers that <see cref="CheckAsync"/> has found good. From then on the same answers lead to the segment that they began.</summary>
    /// <returns>What gives the answers to the run. The caller calls it when everything else is ready for the run to go on.</returns>
    /// <exception cref="AgentHostException">Somebody was faster: see <see cref="CheckAsync"/>.</exception>
    internal Action Accept(IReadOnlyList<InteractionResponse> responses, string digest, int segment)
    {
        Entry[] entries;
        bool isExpired = false;
        lock (_lock)
        {
            entries = Match(responses, ref isExpired);
            if (!isExpired)
            {
                foreach (Entry entry in entries)
                {
                    entry.Phase = Phase.Answered;
                    entry.Timer?.Dispose();
                }

                for (int i = 0; i < entries.Length; i++)
                {
                    entries[i].Response = responses[i];
                }

                _accepted.Add(digest, segment);
            }
        }

        ThrowIfExpired(isExpired);
        return () =>
        {
            for (int i = 0; i < entries.Length; i++)
            {
                entries[i].Answer.SetResult(responses[i]);
            }
        };
    }

    /// <summary>Closes the questions that are still open, because the run ends.</summary>
    /// <returns>Those that ended without an answer, each with whether its time was over.</returns>
    internal IReadOnlyList<(Interaction Interaction, bool IsExpired)> Close()
    {
        lock (_lock)
        {
            foreach (Entry entry in _entries.Where(entry => entry.Phase == Phase.Open))
            {
                entry.Phase = Phase.Cancelled;
                entry.Timer?.Dispose();
            }

            return [.. _entries.Where(entry => entry.Phase != Phase.Answered).Select(entry => (entry.Interaction, entry.Phase == Phase.Expired))];
        }
    }

    /// <summary>Gets the questions that were answered, with the answers.</summary>
    internal IReadOnlyList<(Interaction Interaction, InteractionResponse Response)> GetAnswered()
    {
        lock (_lock)
        {
            return [.. _entries.Where(entry => entry.Response is not null).Select(entry => (entry.Interaction, entry.Response!))];
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            foreach (Entry entry in _entries)
            {
                entry.Timer?.Dispose();
            }
        }
    }

    // Finds the question of each answer, in the order of the answers. The caller has the lock.
    private Entry[] Match(IReadOnlyList<InteractionResponse> responses, ref bool isExpired)
    {
        var found = new List<Entry>();
        foreach (InteractionResponse response in responses)
        {
            Entry? entry = _entries.Find(item => item.Interaction.Id == response.InteractionId);
            if (entry is { Phase: Phase.Open } && entry.Interaction.ExpiresAt <= clock.GetUtcNow())
            {
                // The timer is late. The time counts, not the timer.
                entry.Phase = Phase.Expired;
                entry.Timer?.Dispose();
                isExpired = true;
            }

            if (entry is { Phase: Phase.Expired })
            {
                isExpired = true;
                return [];
            }

            found.Add(entry is { Phase: Phase.Open } ? entry : throw HostErrors.InteractionUnknown());
        }

        return _entries.All(entry => entry.Phase != Phase.Open || found.Contains(entry)) ? [.. found] : throw HostErrors.InteractionPending();
    }

    private void Expire(Entry entry)
    {
        lock (_lock)
        {
            if (entry.Phase != Phase.Open)
            {
                return;
            }

            entry.Phase = Phase.Expired;
        }

        onExpired();
    }

    // Called without the lock, because it stops the run.
    private void ThrowIfExpired(bool isExpired)
    {
        if (isExpired)
        {
            onExpired();
            throw HostErrors.InteractionExpired();
        }
    }

    private sealed class Entry(Interaction interaction, Question question)
    {
        private JsonSchemaValidator? _validator;

        internal Interaction Interaction { get; } = interaction;

        internal Question Question { get; } = question;

        internal JsonSchemaValidator Validator => _validator ??= JsonSchemaValidator.Create(Interaction.ResponseSchema);

        internal TaskCompletionSource<InteractionResponse> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Phase Phase
        {
            get;
            set
            {
                field = value;
                if (value != Phase.Open)
                {
                    // Nobody has to decide any more, and pictures are large.
                    Previews = null;
                }
            }
        }

        internal ApprovalPreviews? Previews { get; set; }

        internal InteractionResponse? Response { get; set; }

        internal ITimer? Timer { get; set; }
    }
}
