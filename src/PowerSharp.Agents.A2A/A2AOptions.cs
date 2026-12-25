// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;
using PowerSharp.Primitives;

namespace PowerSharp.Agents.A2A;

/// <summary>Makes the address from which a client downloads an artifact.</summary>
/// <param name="request">The request that is answered.</param>
/// <param name="workspaceId">The workspace of the artifact.</param>
/// <param name="artifactId">The artifact.</param>
/// <returns>The absolute URL of an endpoint of the application that asks who the client is. It holds no secret, because it is kept and passed on.</returns>
public delegate Uri A2AArtifactUrl(HttpRequest request, string workspaceId, string artifactId);

/// <summary>What a request to an A2A door makes the server do for longer.</summary>
public enum A2AActivity
{
    /// <summary>The agent works. That goes on when the client has gone.</summary>
    Run = 0,

    /// <summary>A client follows a task by an event stream. The one that began or continued the task does not count, because its run does.</summary>
    Stream = 1,
}

/// <summary>Counts what goes on, and refuses what is too much.</summary>
/// <param name="context">The request.</param>
/// <param name="activity">What it wants.</param>
/// <returns>What the door disposes when that is over: when the agent has ended or waits for an answer, or when the stream is closed.</returns>
/// <exception cref="BadHttpRequestException">The request is refused, with the status 429 when there is too much at a time or 503 when the server stops.</exception>
public delegate IDisposable A2AAdmission(HttpContext context, A2AActivity activity);

/// <summary>The settings of an A2A door (<see cref="A2AEndpointRouteBuilderExtensions.MapPowerSharpA2A"/>). The limits on requests are those of the host.</summary>
public sealed record A2AOptions : OptionsBase
{
    /// <summary>The longest <see cref="HeartbeatInterval"/>: a proxy between the server and the client may close a stream that is silent for longer.</summary>
    public static readonly TimeSpan MaxHeartbeatInterval = TimeSpan.FromSeconds(15);

    /// <summary>The default of <see cref="MaxInlineArtifactBytes"/>: 1 MiB.</summary>
    public const long DefaultMaxInlineArtifactBytes = 1L << 20;

    /// <summary>The default of <see cref="TextUpdatesPerSecond"/>.</summary>
    public const int DefaultTextUpdatesPerSecond = 4;

    /// <summary>Gets what makes the address of an artifact that is not sent in the answer itself.</summary>
    public required A2AArtifactUrl ArtifactUrl { get; init; }

    /// <summary>Gets what makes the principal of a request from the user that the application has authenticated. A request without one is answered with 401.</summary>
    public IPrincipalAccessor PrincipalAccessor { get; init; } = ClaimPrincipalAccessor.Default;

    /// <summary>Gets what opens the files that <c>url</c> parts name, or <see langword="null"/>, the default, to refuse such parts.</summary>
    public IA2AUrlPartResolver? UrlPartResolver { get; init; }

    /// <summary>
    /// Gets what limits how much goes on at a time, or <see langword="null"/>, the default, for no limit. A limit on open requests is not enough: a run goes on without one.
    /// </summary>
    public A2AAdmission? Admission { get; init; }

    /// <summary>
    /// Gets what tells until when the sign-in of a request lasts, or <see langword="null"/>, the default, when no sign-in ends. It answers <see langword="null"/> for one that does not. A task that
    /// still works then fails, and its status says why (<see cref="RunRequest.WorkUntil"/>). A client that follows the task by <c>SubscribeToTask</c> with a later sign-in lets it work until
    /// that ends. A request that may read and not let the agent work gets <see cref="DateTimeOffset.MinValue"/>, so that it prolongs nothing.
    /// </summary>
    public Func<HttpContext, DateTimeOffset?>? WorkUntil { get; init; }

    /// <summary>Gets the URL of the door as clients see it, for the Agent Card, or <see langword="null"/> to make it from each request. Behind a proxy it is needed.</summary>
    public Uri? PublicUrl { get; init; }

    /// <summary>Gets the name of the agent in the Agent Card.</summary>
    public string Name { get; init; } = "PowerSharp deck agent";

    /// <summary>Gets what the Agent Card says the agent does.</summary>
    public string Description { get; init; } =
        "Makes, changes, reviews and converts presentations. It asks before it does something that cannot be undone easily.";

    /// <summary>Gets how clients sign in, by the name of each scheme. Any one of them is enough. The default is a bearer token.</summary>
    /// <exception cref="ArgumentNullException">The value or a scheme is <see langword="null"/>.</exception>
    public IReadOnlyDictionary<string, A2ASecurityScheme> SecuritySchemes
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            foreach (A2ASecurityScheme scheme in value.Values)
            {
                ArgumentNullException.ThrowIfNull(scheme, nameof(value));
            }

            field = new SortedDictionary<string, A2ASecurityScheme>(value.ToDictionary(StringComparer.Ordinal), StringComparer.Ordinal).AsReadOnly();
        }
    } = new SortedDictionary<string, A2ASecurityScheme>(StringComparer.Ordinal) { ["bearer"] = A2ASecurityScheme.Bearer() }.AsReadOnly();

    /// <summary>
    /// Gets the size up to which an artifact is part of the answer to the message that asked for it, when the client takes its media type. Larger ones, and those of later requests,
    /// are named by their URL. 0 turns it off.
    /// </summary>
    public long MaxInlineArtifactBytes { get; init; } = DefaultMaxInlineArtifactBytes;

    /// <summary>Gets how many updates a second a stream gets at most with the text that the agent is writing.</summary>
    public int TextUpdatesPerSecond { get; init; } = DefaultTextUpdatesPerSecond;

    /// <summary>Gets how long a stream is silent before it gets a comment line, which clients skip. The default, and the longest, is 15 seconds.</summary>
    public TimeSpan HeartbeatInterval { get; init; } = MaxHeartbeatInterval;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(ArtifactUrl, nameof(ArtifactUrl));
        RequireNotNull(PrincipalAccessor, nameof(PrincipalAccessor));
        if (PublicUrl is { } url && !(url.IsAbsoluteUri && url.Scheme is "https" or "http" && url.Query.Length == 0 && url.Fragment.Length == 0))
        {
            ThrowInvalid(nameof(PublicUrl), "The URL is an absolute HTTP address without a query.");
        }

        if (string.IsNullOrWhiteSpace(Name))
        {
            ThrowInvalid(nameof(Name), "The agent needs a name.");
        }

        if (string.IsNullOrWhiteSpace(Description))
        {
            ThrowInvalid(nameof(Description), "The agent needs a description.");
        }

        if (SecuritySchemes.Count == 0 || SecuritySchemes.Keys.Any(string.IsNullOrWhiteSpace))
        {
            ThrowInvalid(nameof(SecuritySchemes), "The card names at least one scheme, because every request needs a principal.");
        }

        RequireAtLeast(MaxInlineArtifactBytes, 0, nameof(MaxInlineArtifactBytes));
        if (TextUpdatesPerSecond is < 1 or > 60)
        {
            ThrowInvalid(nameof(TextUpdatesPerSecond), "A stream gets 1 to 60 updates a second.");
        }

        if (HeartbeatInterval < TimeSpan.FromMilliseconds(1) || HeartbeatInterval > MaxHeartbeatInterval)
        {
            ThrowInvalid(nameof(HeartbeatInterval), "The interval is at least a millisecond and at most 15 seconds.");
        }
    }
}
