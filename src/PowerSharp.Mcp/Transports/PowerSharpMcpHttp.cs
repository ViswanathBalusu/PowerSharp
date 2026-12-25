// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using PowerSharp.Mcp.Auth;
using PowerSharp.Mcp.Transports;

namespace PowerSharp.Mcp;

/// <summary>
/// Serves a <see cref="PowerSharpMcpServer"/> over HTTP. Only this class and what is behind it needs ASP.NET Core: a server on standard input and output
/// does not load it.
/// </summary>
public static class PowerSharpMcpHttp
{
    /// <summary>Adds the endpoint to an application, and that of the protected-resource metadata when there is authorization.</summary>
    /// <param name="endpoints">The routes of the application.</param>
    /// <param name="server">The server, which the caller disposes after the application.</param>
    /// <param name="options">The settings, or <see langword="null"/> for the default ones. The address in them is not used.</param>
    /// <returns>The endpoint, for example to add a CORS policy.</returns>
    /// <remarks>Authentication of the application itself is not asked: the endpoint checks the tokens as the protocol wants it.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="endpoints"/> or <paramref name="server"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The settings are invalid.</exception>
    public static IEndpointConventionBuilder MapPowerSharpMcp(this IEndpointRouteBuilder endpoints, PowerSharpMcpServer server, McpHttpOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(server);
        options ??= McpHttpOptions.Default;
        options.Validate();
        var transport = new StreamableHttpTransport(server, options);
        if (options.Authorization is { } authorization)
        {
            _ = endpoints.Map(ProtectedResourceMetadata.PathOf(authorization.Resource), (RequestDelegate)transport.HandleMetadataAsync);
        }

        return endpoints.Map(options.Path, (RequestDelegate)transport.HandleAsync);
    }

    /// <summary>Opens the port and serves clients until the host is disposed.</summary>
    /// <param name="server">The server, which the caller disposes after the host.</param>
    /// <param name="options">The settings, or <see langword="null"/> for the default ones, which listen on loopback.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>The running host.</returns>
    /// <remarks>
    /// The host speaks plain HTTP unless <see cref="McpHttpOptions.Certificate"/> is set. On another address than loopback it needs the certificate or a proxy
    /// with TLS (<see cref="McpHttpOptions.TlsTerminatedByProxy"/>), because tokens are readable on the way otherwise.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="server"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The settings are invalid, for example an address other than loopback without authorization or over plain HTTP.</exception>
    /// <exception cref="System.IO.IOException">The port is in use.</exception>
    public static async Task<McpHttpHost> StartHttpAsync(this PowerSharpMcpServer server, McpHttpOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(server);
        options ??= McpHttpOptions.Default;
        options.Validate();
        RequirePort(options);

        // An empty builder reads no settings files, no environment and no command line, and has no log: nothing outside the options changes where it listens.
        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        _ = builder.Services.AddRoutingCore();
        _ = builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxConcurrentConnections = options.MaxConnections;
            kestrel.Listen(options.Endpoint, listen =>
            {
                if (options.Certificate is { } certificate)
                {
                    _ = listen.UseHttps(certificate);
                }
            });
        });
        if (options.Certificate is not null)
        {
            _ = builder.WebHost.UseKestrelHttpsConfiguration();
        }

        WebApplication application = builder.Build();
        try
        {
            _ = application.UseRouting();
            _ = application.MapPowerSharpMcp(server, options);
            await application.StartAsync(cancellationToken).ConfigureAwait(false);
            string address = application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            return new McpHttpHost(application, new Uri(address.TrimEnd('/') + options.Path));
        }
        catch
        {
            await application.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Refuses settings that a server on a port of its own cannot use.</summary>
    internal static void RequirePort(McpHttpOptions options)
    {
        if (options.HostAuthentication is not null)
        {
            throw new ArgumentException("HostAuthentication belongs to an application that maps the endpoint itself. Set Authorization instead.", nameof(options));
        }
    }
}
