// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace PowerSharp.AgentServer.Http;

/// <summary>What a token must allow (FR-AGT-354).</summary>
[Flags]
internal enum AccessGroups
{
    None = 0,
    Read = 1,
    Write = 2,
    Export = 4,
}

/// <summary>What an endpoint takes as its body, which decides how large that can be.</summary>
internal enum RequestBody
{
    None = 0,
    Json = 1,
    File = 2,
    Deck = 3,
}

/// <summary>What an endpoint does to a deck (FR-AGT-351).</summary>
internal enum DeckEffect
{
    /// <summary>It reads only.</summary>
    None = 0,

    /// <summary>It changes something next to a deck, such as a thread, a file or a title.</summary>
    Surroundings = 1,

    /// <summary>It changes decks, by a call of the host.</summary>
    Deck = 2,
}

/// <summary>
/// What the server checks before an endpoint is called. Every endpoint has it: one without is refused, so that nobody can add one and forget the rules.
/// </summary>
internal sealed record EndpointRules
{
    /// <summary>Gets a value indicating whether anybody can call the endpoint, without a token.</summary>
    public bool IsPublic { get; init; }

    /// <summary>Gets what the token must allow.</summary>
    public AccessGroups Access { get; init; } = AccessGroups.Read;

    /// <summary>Gets what the endpoint takes as its body.</summary>
    public RequestBody Body { get; init; }

    /// <summary>Gets what it does to a deck.</summary>
    public DeckEffect Effect { get; init; }

    /// <summary>Gets a value indicating whether a call is a run of the agent.</summary>
    public bool IsRun { get; init; }

    /// <summary>Gets a value indicating whether a call is an event stream that stays open.</summary>
    public bool IsStream { get; init; }

    /// <summary>Gets the names that the query can have.</summary>
    public IReadOnlyList<string> Query { get; init; } = [];
}

/// <summary>Gives endpoints their rules.</summary>
internal static class EndpointRulesExtensions
{
    internal static TBuilder WithRules<TBuilder>(this TBuilder builder, EndpointRules rules)
        where TBuilder : IEndpointConventionBuilder
    {
        return builder.WithMetadata(rules);
    }

    internal static EndpointRules? GetRules(this HttpContext context)
    {
        return context.GetEndpoint()?.Metadata.GetMetadata<EndpointRules>();
    }
}
