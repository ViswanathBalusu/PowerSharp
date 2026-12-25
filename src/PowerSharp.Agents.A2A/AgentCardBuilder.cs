// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Primitives;

namespace PowerSharp.Agents.A2A;

/// <summary>
/// Makes the Agent Card (FR-AGT-251): who the agent is, where and how it is spoken to, how a client signs in and what it can ask for. Everybody may read it, so nothing about a
/// person or a deck is in it. What the door does not do is not named (FR-AGT-265).
/// </summary>
internal sealed class AgentCardBuilder(AgentHost host, A2AOptions options, string path)
{
    /// <summary>Where a client looks for the card.</summary>
    internal const string Address = "/.well-known/agent-card.json";

    private const string Pptx = "application/vnd.openxmlformats-officedocument.presentationml.presentation";
    private const string Text = "text/plain";

    // What a person attaches: decks, pictures and texts (FR-AGT-164).
    private static readonly string[] s_inputModes =
    [
        Text,
        "text/markdown",
        "text/csv",
        "application/json",
        Pptx,
        "application/vnd.ms-powerpoint",
        "application/vnd.oasis.opendocument.presentation",
        "image/png",
        "image/jpeg",
        "image/gif",
        "image/webp",
        "image/svg+xml",
        InteractionParts.ResponseType,
    ];

    /// <summary>Answers a request for the card. It may be kept for some minutes, and asked for again by its tag.</summary>
    internal async Task HandleAsync(HttpContext context)
    {
        byte[] card = A2AJson.Write(Build(options.PublicUrl ?? UrlOf(context.Request)));
        string tag = "\"" + Convert.ToHexStringLower(SHA256.HashData(card).AsSpan(0, 16)) + "\"";
        HttpResponse response = context.Response;
        response.Headers.CacheControl = "public, max-age=300";
        response.Headers.ETag = tag;
        if (context.Request.Headers.IfNoneMatch is { Count: > 0 } known && IsKnown(known, tag))
        {
            response.StatusCode = StatusCodes.Status304NotModified;
            return;
        }

        response.ContentType = A2ADoor.JsonMediaType;
        response.ContentLength = card.Length;
        await response.Body.WriteAsync(card, context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>Makes the card for a door at an address.</summary>
    internal WireAgentCard Build(Uri url)
    {
        string address = url.AbsoluteUri.TrimEnd('/');
        string[] exports = [.. ExportTypes()];
        string[] outputModes = [Text, InteractionParts.QuestionType, .. exports];
        return new WireAgentCard(
            options.Name,
            options.Description,
            [new WireInterface(address, "JSONRPC", A2AHeaders.ProtocolVersion), new WireInterface(address, "HTTP+JSON", A2AHeaders.ProtocolVersion)],
            VersionOf(typeof(AgentHost).Assembly),
            new WireCapabilities(Streaming: true, PushNotifications: false, ExtendedAgentCard: false, [A2uiParts.Extension]),
            new SortedDictionary<string, WireSecurityScheme>(options.SecuritySchemes.ToDictionary(item => item.Key, item => Map(item.Value), StringComparer.Ordinal), StringComparer.Ordinal),
            [
                .. options.SecuritySchemes.Select(item => new WireSecurityRequirement(
                    new SortedDictionary<string, WireScopes>(StringComparer.Ordinal) { [item.Key] = new WireScopes(item.Value.Scopes) })),
            ],
            s_inputModes,
            outputModes,
            [.. Skills(exports)]);
    }

    private static bool IsKnown(StringValues known, string tag)
    {
        return known.Any(value => value is not null && (value == "*" || value.Split(',').Any(item => item.Trim() is { } one && (one == tag || one == "W/" + tag))));
    }

    private static string VersionOf(Assembly assembly)
    {
        // The part after the plus sign is the commit, which is nobody's business.
        string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0.0";
        return version.Split('+')[0];
    }

    private static WireSecurityScheme Map(A2ASecurityScheme scheme)
    {
        return scheme switch
        {
            { HttpScheme: { } http } => new WireSecurityScheme { HttpAuthSecurityScheme = new WireHttpScheme(http, scheme.BearerFormat, scheme.Description) },
            { ApiKeyName: { } key } => new WireSecurityScheme { ApiKeySecurityScheme = new WireKeyScheme(scheme.ApiKeyLocation!, key, scheme.Description) },
            { DiscoveryUrl: { } url } => new WireSecurityScheme { OpenIdConnectSecurityScheme = new WireOpenIdScheme(url.AbsoluteUri, scheme.Description) },
            _ => new WireSecurityScheme { MtlsSecurityScheme = new WireTlsScheme(scheme.Description) },
        };
    }

    // The skills of spec 41 section 5.4, as far as the agent has the tools for them.
    private IEnumerable<WireSkill> Skills(string[] exports)
    {
        if (!host.Options.Tools.ReadOnly)
        {
            yield return new WireSkill(
                "create-deck",
                "Create a deck",
                "Makes a presentation from a prompt, an outline or attached documents. It shows the outline first and builds the slides when it is approved.",
                ["presentation", "slides", "pptx", "outline"],
                ["Make a deck of six slides about our results in the third quarter for the board.", "Turn the attached notes into slides."]);
            yield return new WireSkill(
                "edit-deck",
                "Edit a deck",
                "Changes the presentation of the context by request: texts, slides, pictures, tables, charts and the design.",
                ["presentation", "slides", "pptx", "editing"],
                ["Make the title of slide 3 shorter.", "Add a chart with the numbers of the table on slide 5."]);
        }

        yield return new WireSkill(
            "review-deck",
            "Review a deck",
            "Looks for problems of layout, accessibility and content in a presentation and mends them on request.",
            ["presentation", "slides", "accessibility", "review"],
            ["Check the deck for accessibility problems.", "Which slides have too much text?"]);
        if (exports.Length > 0)
        {
            yield return new WireSkill(
                "convert-deck",
                "Convert a deck",
                "Exports the presentation to PDF, pictures and other formats. The files are artifacts of the task.",
                ["presentation", "conversion", "pdf", "export"],
                ["Export the deck as PDF.", "Give me slide 2 as a PNG."])
            { OutputModes = exports };
        }
    }

    private IEnumerable<string> ExportTypes()
    {
        const string Tool = "export_presentation";
        if (host.Options.Tools.Exclude.Contains(Tool) || host.Options.Tools.Include?.Contains(Tool) == false)
        {
            return [];
        }

        return host.Artifacts.DescribeExportFormats().GetProperty("formats").EnumerateArray()
            .Where(format => format.TryGetProperty("available", out JsonElement available) && available.ValueKind == JsonValueKind.True)
            .Select(format => format.GetProperty("mediaType").GetString()!)
            .Distinct(StringComparer.Ordinal);
    }

    private Uri UrlOf(HttpRequest request)
    {
        return new Uri(UriHelper.BuildAbsolute(request.Scheme, request.Host, request.PathBase, path), UriKind.Absolute);
    }
}
