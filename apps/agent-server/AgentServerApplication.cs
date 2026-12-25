// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PowerSharp.Agents;
using PowerSharp.Agents.AgUi;
using PowerSharp.AgentServer.Api;
using PowerSharp.AgentServer.Auth;
using PowerSharp.AgentServer.Composition;
using PowerSharp.AgentServer.Doors;
using PowerSharp.AgentServer.Http;
using PowerSharp.AgentServer.Lifetime;
using PowerSharp.AgentServer.Logging;
using PowerSharp.AgentServer.Models;

namespace PowerSharp.AgentServer;

/// <summary>Puts the server together (FR-AGT-350): the host, the checks that every request passes and the endpoints.</summary>
public static class AgentServerApplication
{
    /// <summary>Builds the server from its configuration, without starting it.</summary>
    /// <param name="args">The command line.</param>
    /// <param name="services">
    /// Replaces parts of the server, or <see langword="null"/>: an <see cref="IServerChatClientFactory"/> for another model service, or a logger.
    /// </param>
    /// <returns>The application. Start it with <c>RunAsync</c>.</returns>
    public static WebApplication Build(string[] args, Action<IServiceCollection>? services = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        return Build(ServerOptionsReader.Read(ServerConfiguration.Read(args)), services);
    }

    internal static WebApplication Build(ServerOptions options, Action<IServiceCollection>? services = null)
    {
        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { ApplicationName = "PowerSharp.AgentServer", ContentRootPath = AppContext.BaseDirectory });
        _ = builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel => Configure(kestrel, options));
        _ = builder.Logging.SetMinimumLevel(LogLevel.Information)

            // The messages of the web server below a warning have addresses, and what a client puts into one is not ours to keep.
            .AddFilter("Microsoft", LogLevel.Warning).AddFilter("System", LogLevel.Warning)
            .AddSimpleConsole(console =>
            {
                console.SingleLine = true;
                console.TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss'Z' ";
                console.UseUtcTimestamp = true;
            });
        _ = builder.Services.AddRoutingCore();
        _ = builder.Services.AddSingleton(options);
        _ = builder.Services.AddSingleton<RunLimiter>();
        _ = builder.Services.AddSingleton<ScopePolicy>();
        _ = builder.Services.AddSingleton(CreateComposition);
        _ = builder.Services.AddHostedService<GracefulShutdown>();
        _ = builder.Services.Configure<HostOptions>(host => host.ShutdownTimeout = options.ShutdownTimeout + TimeSpan.FromSeconds(30));
        if (options.Bearer is { } bearer)
        {
            _ = builder.Services.AddSingleton(_ => new KeySetClient(bearer.KeysAddress));
            _ = builder.Services.AddSingleton<ITokenAuthentication>(
                provider => BearerTokenAuthentication.Create(bearer, provider.GetRequiredService<KeySetClient>().FetchAsync, provider.GetRequiredService<TimeProvider>()));
        }
        else
        {
            _ = builder.Services.AddSingleton<ITokenAuthentication>(new LoopbackTokenAuthentication());
        }

        if (options.Model is { } model)
        {
            _ = builder.Services.AddSingleton<IServerChatClientFactory>(_ => new ConfiguredChatClientFactory(model));
        }

        services?.Invoke(builder.Services);
        builder.Services.TryAddSingleton(TimeProvider.System);
        WebApplication app = builder.Build();
        try
        {
            Map(app, options);
            return app;
        }
        catch
        {
            // The data root is locked by now.
            app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw;
        }
    }

    private static HostComposition CreateComposition(IServiceProvider services)
    {
        return HostComposition.Create(
            services.GetRequiredService<ServerOptions>(),
            services.GetService<IServerChatClientFactory>(),
            services.GetRequiredService<TimeProvider>(),
            services.GetRequiredService<ILoggerFactory>().CreateLogger(ServerLog.Category));
    }

    private static void Map(WebApplication app, ServerOptions options)
    {
        // Made here, so that a data root that is in use is an error at the start and not of the first request.
        HostComposition composition = app.Services.GetRequiredService<HostComposition>();
        AgentHost host = composition.Host;
        ILogger logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(ServerLog.Category);
        RunLimiter limiter = app.Services.GetRequiredService<RunLimiter>();

        // The order matters: nothing is read, counted or answered from the inside before it is known that the request may come.
        _ = app.UseMiddleware<SecurityHeaders>();
        _ = app.UseMiddleware<ErrorHandler>();
        _ = app.UseMiddleware<OriginAndHostChecks>();
        if (options.AllowedOrigins.Count > 0)
        {
            _ = app.UseMiddleware<CrossOriginAccess>();
        }

        _ = app.UseRouting();
        _ = app.UseMiddleware<AuthenticationMiddleware>();
        _ = app.UseMiddleware<Http.RequestLimits>();
        WebAppFiles.Use(app, options);

        // The endpoints run last, after the files. Without this call the application would put them in front of everything that was added after the routing.
#pragma warning disable ASP0014
        _ = app.UseEndpoints(endpoints => MapEndpoints(endpoints, new ApiServices(host, options, limiter), composition, app.Services.GetRequiredService<TimeProvider>(), logger));
#pragma warning restore ASP0014

        // Only now does the server take requests. Who waits for this line, such as a script that starts it, must not find a closed door.
        _ = app.Lifetime.ApplicationStarted.Register(() => ServerLog.Started(logger, ConfigEndpoint.Version, options.Mode, composition.Models is not null));
        if (!WebAppFiles.Exists(options))
        {
            ServerLog.NoWebApp(logger);
        }
    }

    private static void MapEndpoints(IEndpointRouteBuilder endpoints, ApiServices services, HostComposition composition, TimeProvider clock, ILogger logger)
    {
        new HealthEndpoints(services.Options, composition.Models is not null, services.Limiter, clock, logger).Map(endpoints);
        ProtectedResourceMetadata.Map(endpoints, services.Options);

        // The agent can read, change and export, so a token that starts it must allow all of that. What it can do is only read.
        var run = new EndpointRules { Access = AccessGroups.Read | AccessGroups.Write | AccessGroups.Export, Body = RequestBody.Json, Effect = DeckEffect.Deck, IsRun = true };
        var read = new EndpointRules();
        endpoints.MapPowerSharpAgUi("/agui", services.Host, new AgUiOptions { WorkUntil = context => ServerIdentity.WorkUntil(context, services.Options) }).Add(endpoint =>
            endpoint.Metadata.Add(endpoint.Metadata.OfType<IHttpMethodMetadata>().Any(static methods => methods.HttpMethods.Contains(HttpMethods.Get)) ? read : run));
        if (services.Options.HasA2A)
        {
            A2ADoor.Map(endpoints, services);
        }

        if (services.Options.HasMcp)
        {
            composition.EndWithHost(McpDoor.Map(endpoints, services, clock, logger));
        }

        RouteGroupBuilder api = endpoints.MapGroup("/api/v1");
        ConfigEndpoint.Map(api, services, composition.Models?.DisplayName);
        TemplateEndpoints.Map(api, services);
        WorkspaceEndpoints.Map(api, services);
        ThreadEndpoints.Map(api, services);
        RunEndpoints.Map(api, services);
        CanvasEndpoints.Map(api, services);
        EditEndpoints.Map(api, services);
        SlideViewEndpoints.Map(api, services);
        ChangeEndpoints.Map(api, services);
        SnapshotEndpoints.Map(api, services);
        FileEndpoints.Map(api, services);
        ArtifactEndpoints.Map(api, services);
        InteractionEndpoints.Map(api, services);
        EventStreamEndpoint.Map(api, services);
    }

    private static void Configure(KestrelServerOptions kestrel, ServerOptions options)
    {
        kestrel.AddServerHeader = false;
        kestrel.Limits.MaxConcurrentConnections = options.Limits.Connections;
        kestrel.Limits.MaxRequestBodySize = options.HostLimits.MaxRequestBytes;
        X509Certificate2? certificate = null;
        foreach (ListenAddress address in options.Addresses)
        {
            void Listen(ListenOptions listen)
            {
                if (address.IsHttps)
                {
                    _ = listen.UseHttps(certificate ??= LoadCertificate(options));
                }
            }

            if (address.IsLocalhost)
            {
                kestrel.ListenLocalhost(address.Port, Listen);
            }
            else if (address.Address is { } ip)
            {
                kestrel.Listen(ip, address.Port, Listen);
            }
            else
            {
                kestrel.ListenAnyIP(address.Port, Listen);
            }
        }
    }

    private static X509Certificate2 LoadCertificate(ServerOptions options)
    {
        try
        {
            return X509CertificateLoader.LoadPkcs12FromFile(options.CertificateFile!, options.CertificatePassword?.Reveal());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            throw new ServerConfigurationException("'Tls:Certificate' cannot be read, or 'Tls:CertificatePassword' is wrong.");
        }
    }
}
