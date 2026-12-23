// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PowerSharp.Mcp.Protocol;

namespace PowerSharp.Mcp.Hosting;

/// <summary>
/// <see cref="IMcpServerCore"/> on the official C# SDK (decision D-012). The low-level handlers of the SDK are used, not its attributes or its tool
/// classes, so nothing here needs reflection and the results have exactly the form of the specification.
/// </summary>
internal sealed class SdkServerCore : IMcpServerCore
{
    // A change says only that something is to be read again, so a client that reads slowly loses nothing when the oldest ones go.
    private static readonly BoundedChannelOptions s_changes = new(1024) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true };

    private static readonly byte[] s_noRequest = """{"jsonrpc":"2.0","id":null,"error":{"code":-32600,"message":"The body is not a JSON-RPC request."}}"""u8.ToArray();

    public async Task RunAsync(IMcpApplication application, string principal, Stream input, Stream output, CancellationToken cancellationToken)
    {
        using var legacy = new LegacyHandshake(application.Info.AcceptLegacyClients);
        var changes = Channel.CreateBounded<McpChange>(s_changes);
        McpServerOptions options = Discovery.CreateOptions(application.Info);
        options.Filters.Message.IncomingFilters.Add(next => async (context, token) =>
        {
            if (context.JsonRpcMessage is JsonRpcRequest request)
            {
                legacy.Check(request);
                RequestMetadata.RequireParameters(request);
            }

            await next(context, token).ConfigureAwait(false);
            if (context.JsonRpcMessage is JsonRpcNotification { Method: NotificationMethods.InitializedNotification })
            {
                await legacy.StartAsync(filter => application.SubscribeAsync(new McpCaller(principal, null), filter, change => changes.Writer.TryWrite(change), token).AsTask()).ConfigureAwait(false);
            }
        });
        Connect(options.Handlers, application, principal, legacy, changes.Writer);
        var transport = new StreamServerTransport(input, output, application.Info.Name);
        await using (transport.ConfigureAwait(false))
        {
            var server = McpServer.Create(transport, options);
            await using (server.ConfigureAwait(false))
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                Task sending = SendLegacyChangesAsync(server, changes.Reader, stop.Token);
                try
                {
                    await server.RunAsync(cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    await stop.CancelAsync().ConfigureAwait(false);
                    await sending.ConfigureAwait(false);
                }
            }
        }
    }

    public async Task RunAsync(IMcpApplication application, McpHttpRequest request, IMcpHttpReply reply, CancellationToken cancellationToken)
    {
        if (ExchangeTransport.Read(request.Body.Span) is not { } message)
        {
            await reply.WriteSingleAsync(s_noRequest, (int)McpErrorCode.InvalidRequest, cancellationToken).ConfigureAwait(false);
            return;
        }

        message.Context = new JsonRpcMessageContext { ProtocolVersion = request.ProtocolVersion };
        using var legacy = new LegacyHandshake(application.Info.AcceptLegacyClients);
        McpServerOptions options = Discovery.CreateOptions(application.Info);
        if (request.IsLegacy)
        {
            // Old revisions send changes on a stream of their own, which belongs to a session, and there is none.
            options.Capabilities = new ServerCapabilities { Tools = new ToolsCapability(), Prompts = new PromptsCapability(), Resources = new ResourcesCapability() };
        }

        options.Filters.Message.IncomingFilters.Add(next => (context, token) =>
        {
            if (context.JsonRpcMessage is JsonRpcRequest incoming)
            {
                RequestMetadata.RequireParameters(incoming);
            }

            return next(context, token);
        });
        Connect(options.Handlers, application, request.Principal, legacy, Channel.CreateBounded<McpChange>(s_changes).Writer);
        var transport = new ExchangeTransport(message, reply);
        await using (transport.ConfigureAwait(false))
        {
            var server = McpServer.Create(transport, options);
            await using (server.ConfigureAwait(false))
            {
                await server.RunAsync(cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private static void Connect(McpServerHandlers handlers, IMcpApplication application, string principal, LegacyHandshake legacy, ChannelWriter<McpChange> changes)
    {
        handlers.ListToolsHandler = (request, token) => Guard(request, principal, async caller =>
        {
            McpPage<McpTool> page = await application.ListToolsAsync(caller, request.Params?.Cursor, token).ConfigureAwait(false);
            return new ListToolsResult { Tools = [.. page.Items.Select(ToTool)], NextCursor = page.NextCursor, TimeToLive = page.Cache.TimeToLive, CacheScope = ScopeOf(page.Cache) };
        });
        handlers.CallToolHandler = (request, token) => Guard(request, principal, async caller =>
            ToResult(await application.CallToolAsync(caller, NameOf(request.Params?.Name), request.Params!.Arguments ?? new Dictionary<string, JsonElement>(), token).ConfigureAwait(false)));
        handlers.ListPromptsHandler = (request, token) => Guard(request, principal, async caller =>
        {
            McpPage<McpPrompt> page = await application.ListPromptsAsync(caller, request.Params?.Cursor, token).ConfigureAwait(false);
            return new ListPromptsResult { Prompts = [.. page.Items.Select(ToPrompt)], NextCursor = page.NextCursor, TimeToLive = page.Cache.TimeToLive, CacheScope = ScopeOf(page.Cache) };
        });
        handlers.GetPromptHandler = (request, token) => Guard(request, principal, async caller =>
        {
            string text = await application.GetPromptAsync(caller, NameOf(request.Params?.Name), ToTexts(request.Params!.Arguments), token).ConfigureAwait(false);
            return new GetPromptResult { Messages = [new PromptMessage { Role = Role.User, Content = new TextContentBlock { Text = text } }] };
        });
        handlers.ListResourcesHandler = (request, token) => Guard(request, principal, async caller =>
        {
            McpPage<McpResource> page = await application.ListResourcesAsync(caller, request.Params?.Cursor, token).ConfigureAwait(false);
            return new ListResourcesResult { Resources = [.. page.Items.Select(ToResource)], NextCursor = page.NextCursor, TimeToLive = page.Cache.TimeToLive, CacheScope = ScopeOf(page.Cache) };
        });
        handlers.ListResourceTemplatesHandler = (request, token) => Guard(request, principal, async caller =>
        {
            McpPage<McpResource> page = await application.ListResourceTemplatesAsync(caller, request.Params?.Cursor, token).ConfigureAwait(false);
            return new ListResourceTemplatesResult { ResourceTemplates = [.. page.Items.Select(ToTemplate)], NextCursor = page.NextCursor, TimeToLive = page.Cache.TimeToLive, CacheScope = ScopeOf(page.Cache) };
        });
        handlers.ReadResourceHandler = (request, token) => Guard(request, principal, async caller =>
        {
            McpResourceContent content = await application.ReadResourceAsync(caller, NameOf(request.Params?.Uri), token).ConfigureAwait(false);
            ResourceContents contents = content.Text is { } text
                ? new TextResourceContents { Uri = content.Uri, MimeType = content.MediaType, Text = text }
                : BlobResourceContents.FromBytes(content.Bytes, content.Uri, content.MediaType);
            return new ReadResourceResult { Contents = [contents], TimeToLive = content.Cache.TimeToLive, CacheScope = ScopeOf(content.Cache) };
        });
        handlers.SubscriptionsListenHandler = (request, token) => Guard(request, principal, async caller =>
        {
            await ListenAsync(application, caller, request, token).ConfigureAwait(false);
            return new EmptyResult();
        });
        handlers.SubscribeToResourcesHandler = (request, token) => Guard(request, principal, async caller =>
        {
            string uri = NameOf(request.Params?.Uri);
            await legacy.AddAsync(uri, async () =>
            {
                McpSubscription subscription = await application.SubscribeAsync(caller, new McpSubscriptionFilter(false, false, false, [uri]), change => changes.TryWrite(change), token).ConfigureAwait(false);
                if (subscription.Accepted.Uris.Count == 0)
                {
                    subscription.Dispose();
                    throw Server.ErrorMapping.UnknownResource(uri);
                }

                return subscription;
            }).ConfigureAwait(false);
            return new EmptyResult();
        });
        handlers.UnsubscribeFromResourcesHandler = (request, _) =>
        {
            legacy.Remove(NameOf(request.Params?.Uri));
            return ValueTask.FromResult(new EmptyResult());
        };
    }

    // Runs a handler for the caller and turns failures of the protocol into the errors of the revision that the client speaks.
    private static async ValueTask<TResult> Guard<TParameters, TResult>(RequestContext<TParameters> request, string principal, Func<McpCaller, Task<TResult>> handle)
    {
        string? version = request.JsonRpcRequest.Context?.ProtocolVersion ?? request.Server.NegotiatedProtocolVersion;
        try
        {
            return await handle(new McpCaller(principal, version)).ConfigureAwait(false);
        }
        catch (McpFailureException failure) when (failure.Kind == McpFailureKind.MissingClientCapability)
        {
            throw new MissingRequiredClientCapabilityException(CapabilityOf(failure.Subject!), failure.Message);
        }
        catch (McpFailureException failure)
        {
            bool isOld = version is null || string.CompareOrdinal(version, Discovery.CurrentVersion) < 0;
            var error = new McpProtocolException(
                failure.Message, failure.Kind == McpFailureKind.ResourceNotFound && isOld ? McpErrorCode.ResourceNotFound : McpErrorCode.InvalidParams);
            if (failure.Kind == McpFailureKind.ResourceNotFound && failure.Subject is { } uri)
            {
                error.Data["uri"] = uri;
            }

            throw error;
        }
    }

    // One stream of notifications: the acknowledgement first, then the changes in their order, each with the ID of the subscription (FR-AIS-221).
    private static async Task ListenAsync(IMcpApplication application, McpCaller caller, RequestContext<SubscriptionsListenRequestParams> request, CancellationToken cancellationToken)
    {
        SubscriptionsListenNotifications wanted = request.Params?.Notifications ?? throw new McpFailureException(McpFailureKind.InvalidParameters, "The request must include 'notifications'.");
        var changes = Channel.CreateBounded<McpChange>(s_changes);
        using McpSubscription subscription = await application.SubscribeAsync(
            caller,
            new McpSubscriptionFilter(wanted.ToolsListChanged == true, wanted.PromptsListChanged == true, wanted.ResourcesListChanged == true, [.. wanted.ResourceSubscriptions ?? []]),
            change => changes.Writer.TryWrite(change),
            cancellationToken).ConfigureAwait(false);
        RequestId id = request.JsonRpcRequest.Id;
        McpSubscriptionFilter accepted = subscription.Accepted;
        var honoured = new JsonObject();
        AddFlag(honoured, "toolsListChanged", accepted.Tools);
        AddFlag(honoured, "promptsListChanged", accepted.Prompts);
        AddFlag(honoured, "resourcesListChanged", accepted.Resources);
        if (accepted.Uris.Count > 0)
        {
            honoured["resourceSubscriptions"] = new JsonArray([.. accepted.Uris.Select(static uri => (JsonNode)uri)]);
        }

        await SendAsync(request.Server, NotificationMethods.SubscriptionsAcknowledgedNotification, new JsonObject { ["notifications"] = honoured }, id, cancellationToken).ConfigureAwait(false);
        await foreach (McpChange change in changes.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            (string method, JsonObject parameters) = MessageOf(change);
            await SendAsync(request.Server, method, parameters, id, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task SendLegacyChangesAsync(McpServer server, ChannelReader<McpChange> changes, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (McpChange change in changes.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                (string method, JsonObject parameters) = MessageOf(change);
                await SendAsync(server, method, parameters, null, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The client is gone or the server stops: nobody is left to tell.
        }
    }

    private static Task SendAsync(McpServer server, string method, JsonObject parameters, RequestId? subscription, CancellationToken cancellationToken)
    {
        if (subscription is { } id)
        {
            parameters["_meta"] = new JsonObject
            {
                [MetaKeys.SubscriptionId] = id.Id is long number ? JsonValue.Create(number) : JsonValue.Create(Convert.ToString(id.Id, CultureInfo.InvariantCulture)),
            };
        }

        return server.SendMessageAsync(new JsonRpcNotification { Method = method, Params = parameters.Count == 0 ? null : parameters }, cancellationToken);
    }

    private static (string Method, JsonObject Parameters) MessageOf(McpChange change)
    {
        return change.Kind switch
        {
            McpChangeKind.Tools => (NotificationMethods.ToolListChangedNotification, []),
            McpChangeKind.Prompts => (NotificationMethods.PromptListChangedNotification, []),
            McpChangeKind.Resources => (NotificationMethods.ResourceListChangedNotification, []),
            _ => (NotificationMethods.ResourceUpdatedNotification, new JsonObject { ["uri"] = change.Uri }),
        };
    }

    private static void AddFlag(JsonObject target, string name, bool value)
    {
        if (value)
        {
            target[name] = true;
        }
    }

    private static string NameOf(string? name)
    {
        return name ?? throw new McpFailureException(McpFailureKind.InvalidParameters, "The request lacks a name or a URI.");
    }

    private static Dictionary<string, string> ToTexts(IDictionary<string, JsonElement>? arguments)
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string name, JsonElement value) in arguments ?? new Dictionary<string, JsonElement>())
        {
            texts[name] = value.ValueKind == JsonValueKind.String
                ? value.GetString()!
                : throw new McpFailureException(McpFailureKind.InvalidParameters, "The arguments of a prompt are strings.");
        }

        return texts;
    }

    private static ClientCapabilities CapabilityOf(string name)
    {
        // Every capability is an object, so the name alone says what the client has to declare.
        return new JsonObject { [name] = new JsonObject() }.Deserialize(McpJsonUtilities.DefaultOptions.GetTypeInfo(typeof(ClientCapabilities))) as ClientCapabilities ?? new ClientCapabilities();
    }

    private static CacheScope ScopeOf(McpCache cache)
    {
        return cache.IsPublic ? CacheScope.Public : CacheScope.Private;
    }

    private static IList<Icon>? ToIcons(string? icon)
    {
        return icon is null ? null : [new Icon { Source = icon, MimeType = "image/svg+xml", Sizes = ["any"] }];
    }

    private static Tool ToTool(McpTool tool)
    {
        return new Tool
        {
            Name = tool.Name,
            Title = tool.Title,
            Description = tool.Description,
            InputSchema = tool.InputSchema,
            OutputSchema = tool.OutputSchema,
            Icons = ToIcons(tool.Icon),
            Annotations = tool.Annotations is { } hints
                ? new ToolAnnotations
                {
                    Title = tool.Title,
                    ReadOnlyHint = hints.ReadOnly,
                    DestructiveHint = hints.Destructive,
                    IdempotentHint = hints.Idempotent,
                    OpenWorldHint = hints.OpenWorld,
                }
                : null,
        };
    }

    private static Prompt ToPrompt(McpPrompt prompt)
    {
        return new Prompt
        {
            Name = prompt.Name,
            Title = prompt.Title,
            Description = prompt.Description,
            Icons = ToIcons(prompt.Icon),
            Arguments = [.. prompt.Arguments.Select(static argument => new PromptArgument { Name = argument.Name, Description = argument.Description, Required = argument.IsRequired })],
        };
    }

    private static Resource ToResource(McpResource resource)
    {
        return new Resource
        {
            Uri = resource.Uri,
            Name = resource.Name,
            Title = resource.Title,
            Description = resource.Description,
            MimeType = resource.MediaType,
            Icons = ToIcons(resource.Icon),
        };
    }

    private static ResourceTemplate ToTemplate(McpResource resource)
    {
        return new ResourceTemplate
        {
            UriTemplate = resource.Uri,
            Name = resource.Name,
            Title = resource.Title,
            Description = resource.Description,
            MimeType = resource.MediaType,
            Icons = ToIcons(resource.Icon),
        };
    }

    private static CallToolResult ToResult(McpToolResult result)
    {
        var content = new List<ContentBlock>();
        foreach (McpImage image in result.Images)
        {
            content.Add(ImageContentBlock.FromBytes(image.Data, image.MediaType));
        }

        content.Add(new TextContentBlock { Text = result.Text });
        foreach (McpResource link in result.Links)
        {
            content.Add(new ResourceLinkBlock { Uri = link.Uri, Name = link.Name, Title = link.Title, Description = link.Description, MimeType = link.MediaType });
        }

        return new CallToolResult { Content = content, StructuredContent = result.Structured, IsError = result.IsError ? true : null };
    }
}
