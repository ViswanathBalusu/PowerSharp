// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Mcp.Server;

// The members have setters: the source-generated reader passes every init-only member, so an absent one would lose its default value.
internal sealed record OpenArguments
{
    public required string Path { get; set; }

    public string? Name { get; set; }
}

internal sealed record CreateArguments
{
    public string? Name { get; set; }
}

internal sealed record SaveArguments
{
    public string? Deck { get; set; }

    public required string Path { get; set; }

    public bool Overwrite { get; set; }

    public JsonElement? OdpSaveOptions { get; set; }

    public JsonElement? PptSaveOptions { get; set; }

    public JsonElement? Package { get; set; }
}

internal sealed record CloseArguments
{
    public required string Deck { get; set; }
}

internal sealed record NoArguments;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(OpenArguments))]
[JsonSerializable(typeof(CreateArguments))]
[JsonSerializable(typeof(SaveArguments))]
[JsonSerializable(typeof(CloseArguments))]
[JsonSerializable(typeof(NoArguments))]
internal sealed partial class SessionToolJsonContext : JsonSerializerContext;
