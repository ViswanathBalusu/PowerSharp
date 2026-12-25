// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace PowerSharp.Agents.AgUi;

/// <summary>
/// Says by GET what the run endpoint next to it can do (FR-AGT-216). AG-UI 1.0 has no message for that. The answer is the same for every principal and names no workspace, but only somebody whom the
/// application knows gets it, because the tools and limits say how the host is set up.
/// </summary>
internal sealed class CapabilitiesEndpoint(AgentHost host, AgUiOptions options)
{
    /// <summary>What the route has after that of the run endpoint.</summary>
    internal const string Suffix = "/capabilities";

    // The settings of a host never change.
    private readonly Lazy<byte[]> _document = new(() => AgUiJson.Write(Describe(host)));

    internal async Task HandleAsync(HttpContext context)
    {
        HttpResponse response = context.Response;
        if (options.PrincipalAccessor.GetPrincipal(context.User) is null)
        {
            await AgUiErrorMapper.WriteAsync(response, StatusCodes.Status401Unauthorized, "Sign in first.").ConfigureAwait(false);
            return;
        }

        response.ContentType = "application/json";
        response.Headers.CacheControl = "no-store";
        await response.Body.WriteAsync(_document.Value, context.RequestAborted).ConfigureAwait(false);
    }

    private static CapabilitiesDocument Describe(AgentHost host)
    {
        AgentHostOptions settings = host.Options;
        AgentHostLimits limits = settings.Limits;
        RunBudget budget = settings.Budget;
        var features = new List<string> { "a2ui" };
        if (settings.Reasoning == ReasoningPolicy.Forwarded)
        {
            features.Add("reasoning");
        }

        if (settings.AllowClientTools)
        {
            features.Add("clientTools");
        }

        return new CapabilitiesDocument(
            RunAgentInputReader.ProtocolVersion,
            [.. Enum.GetNames<InteractionKind>().Select(JsonNamingPolicy.CamelCase.ConvertName)],
            host.ToolNames,
            new CapabilityLimits
            {
                RequestBytes = limits.MaxRequestBytes,
                RequestMessages = limits.MaxRequestMessages,
                JsonDepth = limits.MaxJsonDepth,
                JsonStringBytes = limits.MaxJsonStringBytes,
                JsonArrayItems = limits.MaxJsonArrayItems,
                ContextBytes = limits.MaxClientContextBytes,
                MessagesPerThread = limits.MaxMessagesPerThread,
                ThreadsPerWorkspace = limits.MaxThreadsPerWorkspace,
                DeckUploadBytes = limits.MaxDeckUploadBytes,
                FileUploadBytes = limits.MaxFileUploadBytes,
                UploadsPerWorkspace = limits.MaxUploadsPerWorkspace,
                ModelCallsPerRun = budget.MaxModelCalls,
                ToolCallsPerRun = budget.MaxToolCalls,
                RunMilliseconds = (long)budget.MaxDuration.TotalMilliseconds,
                InteractionMilliseconds = (long)limits.InteractionTimeout.TotalMilliseconds,
            },
            features);
    }
}

/// <summary>What an AG-UI endpoint of PowerSharp can do.</summary>
/// <param name="ProtocolVersion">The version of AG-UI.</param>
/// <param name="InteractionKinds">The kinds of questions that an interrupt can have.</param>
/// <param name="Tools">The names of the tools of the agent.</param>
/// <param name="Limits">What a request and a run may take.</param>
/// <param name="Features">The optional features that are switched on: <c>a2ui</c> for clients that ask for surfaces, <c>reasoning</c>, and <c>clientTools</c>.</param>
internal sealed record CapabilitiesDocument(
    string ProtocolVersion, IReadOnlyList<string> InteractionKinds, IReadOnlyList<string> Tools, CapabilityLimits Limits, IReadOnlyList<string> Features);

/// <summary>The limits in the document. A time is in milliseconds.</summary>
internal sealed record CapabilityLimits
{
    public required long RequestBytes { get; init; }

    public required int RequestMessages { get; init; }

    public required int JsonDepth { get; init; }

    public required int JsonStringBytes { get; init; }

    public required int JsonArrayItems { get; init; }

    public required int ContextBytes { get; init; }

    public required int MessagesPerThread { get; init; }

    public required int ThreadsPerWorkspace { get; init; }

    public required long DeckUploadBytes { get; init; }

    public required long FileUploadBytes { get; init; }

    public required int UploadsPerWorkspace { get; init; }

    public required int ModelCallsPerRun { get; init; }

    public required int ToolCallsPerRun { get; init; }

    public required long RunMilliseconds { get; init; }

    public required long InteractionMilliseconds { get; init; }
}
