// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace PowerSharp.Agents.AgUi;

/// <summary>Lets clients of the AG-UI protocol 1.0 talk to the deck agent of an <see cref="AgentHost"/> (spec 41 section 4.8).</summary>
public static class AgUiEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Adds the endpoint to an application. A client sends a <c>RunAgentInput</c> with POST and gets a stream of events: one segment of a run of the deck agent, which ends when
    /// the run ends or has a question to the person.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The endpoint does not authenticate: the application does that before, and <see cref="AgUiOptions.PrincipalAccessor"/> makes the <see cref="Principal"/> of
    /// <see cref="HttpContext.User"/>. Without one the answer is 401. The policies of the application for authorization, rates and origins go on the builder that is returned.
    /// </para>
    /// <para>
    /// The threads on the server are the history. Of the messages of a request only the new ones of the person count; the others say how much of the thread the client has. A
    /// client that sends fewer of them than the thread has goes back to that point: the model does not see the later messages any more, and the deck stays as it is.
    /// </para>
    /// <para>When the client closes the stream, the run is cancelled. What it changed before stays in the deck and can be undone.</para>
    /// <para>
    /// A GET at the route with <c>/capabilities</c> after it says what the endpoint can do: the version of the protocol, the kinds of questions, the names of the tools, the limits and the
    /// optional features that are on. It needs a principal as well, and the policies on the builder hold for both.
    /// </para>
    /// </remarks>
    /// <param name="endpoints">The routes of the application.</param>
    /// <param name="pattern">The route, for example <c>/agui</c>.</param>
    /// <param name="host">The host, which the application disposes after it has stopped.</param>
    /// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
    /// <returns>Both endpoints, to add policies of the application to them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="endpoints"/>, <paramref name="pattern"/> or <paramref name="host"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The settings are invalid.</exception>
    public static IEndpointConventionBuilder MapPowerSharpAgUi(
        this IEndpointRouteBuilder endpoints, [StringSyntax("Route")] string pattern, AgentHost host, AgUiOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(host);
        options ??= AgUiOptions.Default;
        options.Validate();

        // The overloads for a RequestDelegate bind nothing by reflection.
        return new Builders(
            endpoints.MapPost(pattern, (RequestDelegate)new AgUiEndpoint(host, options).HandleAsync),
            endpoints.MapGet(pattern.TrimEnd('/') + CapabilitiesEndpoint.Suffix, (RequestDelegate)new CapabilitiesEndpoint(host, options).HandleAsync));
    }

    // A policy that the application adds must not leave one of the endpoints open.
    private sealed class Builders(params IEndpointConventionBuilder[] all) : IEndpointConventionBuilder
    {
        public void Add(Action<EndpointBuilder> convention)
        {
            foreach (IEndpointConventionBuilder builder in all)
            {
                builder.Add(convention);
            }
        }

        public void Finally(Action<EndpointBuilder> finallyConvention)
        {
            foreach (IEndpointConventionBuilder builder in all)
            {
                builder.Finally(finallyConvention);
            }
        }
    }
}
