// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// Lets a run go on with the answers of a person (FR-AGT-131, FR-AGT-132). An answer counts only for the run that the principal owns and for a question that is open in it; what
/// is wrong with a request changes neither the run nor the deck.
/// </summary>
internal sealed class ResumeHandler(AgentHostOptions options, WorkspaceCatalog workspaces)
{
    private const string Pointer = "/responses";

    /// <summary>Accepts the answers and subscribes the caller to the segment that they begin.</summary>
    internal async ValueTask<RunEventLog.Subscription> ResumeAsync(AgentRun run, ResumeRequest request, CancellationToken cancellationToken)
    {
        ClientStateValidator.Validate(request.Client);
        InteractionResponse[] responses = Read(request.Responses);
        string digest = DigestOf(responses);
        if (run.Interactions.FindSegment(digest) is { } known)
        {
            return Join(run, request, known);
        }

        if (run.Cancellation.Reason == RunStop.None && run.State == RunState.Waiting)
        {
            // Before the lock: a check can read the deck.
            try
            {
                await run.Interactions.CheckAsync(responses, cancellationToken).ConfigureAwait(false);
            }
            catch (AgentHostException) when (run.Interactions.FindSegment(digest) is not null)
            {
                // The same call came twice at the same time, and the other one was accepted since this one looked.
            }
        }

        Action answer;
        RunEventLog.Subscription events;
        using (WorkspaceAccess access = await workspaces.AcquireAsync(run.Context.Principal, run.Context.WorkspaceId, exclusive: true, cancellationToken).ConfigureAwait(false))
        {
            if (run.Interactions.FindSegment(digest) is { } other)
            {
                // The same call came twice at the same time.
                return Join(run, request, other);
            }

            // What it has to say about a run that does not wait any more: the question is unknown, answered or expired.
            int segment = run.Events.NextSegment;
            if (run.State != RunState.Waiting || run.Cancellation.Reason != RunStop.None)
            {
                run.Interactions.RequireOpen(responses);
                throw HostErrors.InteractionUnknown();
            }

            answer = run.Interactions.Accept(responses, digest, segment);

            // From here on the answers count, and nothing cancels the call.
            run.Deadline.Extend(request.WorkUntil);
            run.Resume(access, responses);
            events = Join(run, request, segment);
        }

        answer();
        return events;
    }

    private static RunEventLog.Subscription Join(AgentRun run, ResumeRequest request, int segment)
    {
        run.Deadline.Extend(request.WorkUntil);
        run.Join();
        return run.Events.SubscribeToSegment(segment);
    }

    // The answers belong to the caller, who can throw the document away that they are in.
    private InteractionResponse[] Read(IReadOnlyList<InteractionResponse> responses)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        long bytes = 0;
        var read = new InteractionResponse[responses.Count];
        for (int i = 0; i < read.Length; i++)
        {
            string pointer = Pointer + "/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (responses[i] is not { InteractionId: { } id } response || !Enum.IsDefined(response.Status))
            {
                throw HostErrors.Rejected("An answer names a question and says whether the person has answered it.", pointer);
            }

            if (!ids.Add(id))
            {
                throw HostErrors.Rejected("Two answers are for the same question.", pointer);
            }

            JsonElement? payload = null;
            if (response.Status == InteractionStatus.Resolved && response.Payload is { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) } given)
            {
                bytes += Encoding.UTF8.GetByteCount(given.GetRawText());
                if (bytes > options.Limits.MaxRequestBytes || !HostText.IsWithinDepth(given, options.Limits.MaxJsonDepth))
                {
                    throw HostErrors.Rejected("The answer is larger or nests deeper than the host allows.", pointer + "/payload");
                }

                payload = given.Clone();
            }

            read[i] = response with { Payload = payload };
        }

        return read;
    }

    // The same answers in another order, or with other white space, are the same.
    private static string DigestOf(InteractionResponse[] responses)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (InteractionResponse response in responses.OrderBy(item => item.InteractionId, StringComparer.Ordinal))
        {
            hash.AppendData(SHA256.HashData(Encoding.UTF8.GetBytes(response.InteractionId)));
            hash.AppendData([(byte)response.Status, response.Payload is null ? (byte)0 : (byte)1]);
            hash.AppendData(response.Payload is { } payload ? CanonicalJson.Hash(payload) : new byte[SHA256.HashSizeInBytes]);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
