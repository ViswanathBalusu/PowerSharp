// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Linq;
using System.Text.Json;
using PowerSharp.Mcp.Server;

namespace PowerSharp.Mcp.Auth;

/// <summary>The OAuth 2.0 protected resource metadata of RFC 9728 (FR-AIS-123).</summary>
internal static class ProtectedResourceMetadata
{
    private const string WellKnown = "/.well-known/oauth-protected-resource";

    /// <summary>Gets the path of the document: the well-known name comes before the path of the resource (RFC 9728 section 3.1).</summary>
    internal static string PathOf(Uri resource)
    {
        string path = resource.AbsolutePath;
        return path == "/" ? WellKnown : WellKnown + path;
    }

    /// <summary>Gets the address of the document for the challenge. It comes from the settings and never from the request.</summary>
    internal static string AddressOf(Uri resource)
    {
        return resource.GetLeftPart(UriPartial.Authority) + PathOf(resource);
    }

    internal static ReadOnlyMemory<byte> Write(McpAuthorizationOptions options)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("resource", options.Resource.OriginalString);
            writer.WriteStartArray("authorization_servers");
            foreach (Uri server in options.AuthorizationServers)
            {
                writer.WriteStringValue(server.OriginalString);
            }

            writer.WriteEndArray();
            writer.WriteStartArray("scopes_supported");
            foreach (string scope in new[] { options.ReadScope, options.WriteScope, options.ExportScope }.OfType<string>().Distinct(StringComparer.Ordinal))
            {
                writer.WriteStringValue(scope);
            }

            writer.WriteEndArray();
            writer.WriteStartArray("bearer_methods_supported");
            writer.WriteStringValue("header");
            writer.WriteEndArray();
            writer.WriteString("resource_name", Catalog.ServerTitle);
            writer.WriteEndObject();
        }

        return buffer.WrittenMemory;
    }
}
