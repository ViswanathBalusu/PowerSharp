// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Auth;
using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Api;

/// <summary>
/// The settings that a front end needs (FR-AGT-361). They are written member by member, so a new setting of the server is not in them until somebody puts it there. No address
/// of the model, no directory and no claim of a token is.
/// </summary>
internal static class ConfigEndpoint
{
    /// <summary>Gets the version of the server, without the commit.</summary>
    internal static string Version { get; } =
        (typeof(ConfigEndpoint).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0").Split('+')[0];

    internal static void Map(IEndpointRouteBuilder api, ApiServices services, string? modelName)
    {
        ConfigResource config = Create(services, modelName);
        _ = api.MapGet("/config", (RequestDelegate)(context => ApiServices.WriteAsync(context, StatusCodes.Status200OK, config, ApiJsonContext.Default.ConfigResource)))
            .WithRules(new EndpointRules());
    }

    private static ConfigResource Create(ApiServices services, string? modelName)
    {
        ServerOptions options = services.Options;
        AgentHostLimits host = services.Host.Options.Limits;
        return new ConfigResource(
            Version,
            new AuthenticationResource(
                options.Mode, options.Bearer?.Authority.OriginalString, options.Bearer?.ClientId, [.. new ScopePolicy(options).ScopesOf(AccessGroups.Read | AccessGroups.Write | AccessGroups.Export)]),
            modelName is null ? null : new ModelResource(modelName),
            new DoorsResource(AgUi: true, Mcp: options.HasMcp, A2A: options.HasA2A),
            new LimitsResource(
                host.MaxRequestBytes,
                host.MaxDeckUploadBytes,
                host.MaxFileUploadBytes,
                host.MaxUploadsPerWorkspace,
                host.MaxArtifactBytesPerWorkspace,
                options.Limits.WorkspacesPerPrincipal,
                host.MaxThreadsPerWorkspace,
                options.Limits.RunsPerPrincipal,
                options.Limits.StreamsPerPrincipal,
                options.Limits.RequestsPerMinute),
            services.Host.Artifacts.DescribeExportFormats());
    }
}
