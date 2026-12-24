// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Auth;

/// <summary>Tells clients where to get a token and what it can allow (FR-AGT-354, RFC 9728). It is there in the bearer mode only, for everybody.</summary>
internal static class ProtectedResourceMetadata
{
    internal const string Path = "/.well-known/oauth-protected-resource";

    internal static string AddressOf(ServerOptions options)
    {
        return ResourceOf(options) + Path;
    }

    internal static void Map(IEndpointRouteBuilder endpoints, ServerOptions options)
    {
        if (options.Bearer is null)
        {
            return;
        }

        ReadOnlyMemory<byte> document = Write(options, options.Bearer);
        _ = endpoints.MapGet(Path, (RequestDelegate)(async context =>
        {
            context.Response.ContentType = "application/json";
            context.Response.Headers.CacheControl = "public, max-age=3600";
            await context.Response.Body.WriteAsync(document, context.RequestAborted);
        })).WithRules(new EndpointRules { IsPublic = true });
    }

    private static string ResourceOf(ServerOptions options)
    {
        return options.PublicAddress!.GetLeftPart(UriPartial.Authority);
    }

    private static ReadOnlyMemory<byte> Write(ServerOptions options, BearerOptions bearer)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("resource", ResourceOf(options));
            writer.WriteStartArray("authorization_servers");
            writer.WriteStringValue(bearer.Authority.OriginalString);
            writer.WriteEndArray();
            writer.WriteStartArray("scopes_supported");
            foreach (string scope in new ScopePolicy(options).ScopesOf(AccessGroups.Read | AccessGroups.Write | AccessGroups.Export))
            {
                writer.WriteStringValue(scope);
            }

            writer.WriteEndArray();
            writer.WriteStartArray("bearer_methods_supported");
            writer.WriteStringValue("header");
            writer.WriteEndArray();
            writer.WriteString("resource_name", "PowerSharp agent server");
            writer.WriteEndObject();
        }

        return buffer.WrittenMemory;
    }
}
