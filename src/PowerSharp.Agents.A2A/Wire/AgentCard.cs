// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;

namespace PowerSharp.Agents.A2A;

/// <summary>The Agent Card.</summary>
internal sealed record WireAgentCard(
    string Name,
    string Description,
    IReadOnlyList<WireInterface> SupportedInterfaces,
    string Version,
    WireCapabilities Capabilities,
    IReadOnlyDictionary<string, WireSecurityScheme> SecuritySchemes,
    IReadOnlyList<WireSecurityRequirement> SecurityRequirements,
    IReadOnlyList<string> DefaultInputModes,
    IReadOnlyList<string> DefaultOutputModes,
    IReadOnlyList<WireSkill> Skills);

/// <summary>An address of the agent and what is spoken there.</summary>
internal sealed record WireInterface(string Url, string ProtocolBinding, string ProtocolVersion);

/// <summary>What the agent can do beyond the required operations.</summary>
internal sealed record WireCapabilities(bool Streaming, bool PushNotifications, bool ExtendedAgentCard, IReadOnlyList<WireExtension> Extensions);

/// <summary>An extension that the agent knows.</summary>
internal sealed record WireExtension(string Uri, string Description, bool Required, JsonElement Params);

/// <summary>A way to sign in. Exactly one member is there.</summary>
internal sealed record WireSecurityScheme
{
    public WireKeyScheme? ApiKeySecurityScheme { get; init; }

    public WireHttpScheme? HttpAuthSecurityScheme { get; init; }

    public WireOpenIdScheme? OpenIdConnectSecurityScheme { get; init; }

    public WireTlsScheme? MtlsSecurityScheme { get; init; }
}

internal sealed record WireKeyScheme(string Location, string Name, string? Description);

internal sealed record WireHttpScheme(string Scheme, string? BearerFormat, string? Description);

internal sealed record WireOpenIdScheme(string OpenIdConnectUrl, string? Description);

internal sealed record WireTlsScheme(string? Description);

/// <summary>Schemes that are needed together.</summary>
internal sealed record WireSecurityRequirement(IReadOnlyDictionary<string, WireScopes> Schemes);

internal sealed record WireScopes(IReadOnlyList<string> List);

/// <summary>Something that the agent does.</summary>
internal sealed record WireSkill(string Id, string Name, string Description, IReadOnlyList<string> Tags, IReadOnlyList<string> Examples)
{
    public IReadOnlyList<string>? InputModes { get; init; }

    public IReadOnlyList<string>? OutputModes { get; init; }
}
