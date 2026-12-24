// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace PowerSharp.Agents.A2A;

/// <summary>Lets other agents give work to the deck agent of an <see cref="AgentHost"/> over the A2A protocol 1.0 (spec 41 section 4.9).</summary>
public static class A2AEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Adds the JSON-RPC and the HTTP+JSON binding of A2A to an application, both under the same address, and the Agent Card at <c>/.well-known/agent-card.json</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The endpoints do not authenticate: the application does that before, and <see cref="A2AOptions.PrincipalAccessor"/> makes the <see cref="Principal"/> of
    /// <see cref="HttpContext.User"/>. Without one the answer is 401. The policies of the application for authorization, rates and origins go on the builder that is returned. The
    /// Agent Card is not part of it, because every client reads the card before it can sign in.
    /// </para>
    /// <para>
    /// A task is a run of the host, and a context is a thread. A task goes on when its client is gone, until nobody has asked for it for the time of
    /// <see cref="AgentHostLimits.SubscriberTimeout"/>. The host remembers a number of tasks in memory; a restart forgets them, but neither the threads nor the decks.
    /// </para>
    /// </remarks>
    /// <param name="endpoints">The routes of the application itself, because the Agent Card has a fixed address.</param>
    /// <param name="basePath">The path of the door without parameters, for example <c>/a2a</c>.</param>
    /// <param name="host">The host, which the application disposes after it has stopped.</param>
    /// <param name="options">The settings.</param>
    /// <returns>The endpoints that need a principal, to add policies of the application to them.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The settings are invalid, or <paramref name="basePath"/> does not begin with a slash or has a parameter.</exception>
    public static IEndpointConventionBuilder MapPowerSharpA2A(
        this IEndpointRouteBuilder endpoints, [StringSyntax("Route")] string basePath, AgentHost host, A2AOptions options)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(basePath);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        string path = basePath.TrimEnd('/');
        if (path.Length < 2 || path[0] != '/' || path.AsSpan().IndexOfAny('{', '}', '*') >= 0)
        {
            throw new ArgumentException("The path begins with a slash and has no parameters.", nameof(basePath));
        }

        // A policy that the application has for everything must not hide the card.
        _ = endpoints.MapGet(AgentCardBuilder.Address, (RequestDelegate)new AgentCardBuilder(host, options, path).HandleAsync).WithMetadata(new AllowAnonymousAttribute());
        RouteGroupBuilder group = endpoints.MapGroup(path);
        var door = new A2ADoor(host, options);
        new JsonRpcBinding(door).Map(group);
        new HttpJsonBinding(door).Map(group);
        return group;
    }
}
