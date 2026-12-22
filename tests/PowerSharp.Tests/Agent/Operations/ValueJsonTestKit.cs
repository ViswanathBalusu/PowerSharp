// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>An operation that carries every shared JSON value, to show how an operation record declares them (T09.13.01, T10.16.01).</summary>
internal sealed record PlaceOperation() : DeckOperation("place")
{
    /// <summary>Gets the optional width.</summary>
    public LengthJson? Width { get; init; }

    /// <summary>Gets the required bounds.</summary>
    public required BoundsJson Bounds { get; init; }

    /// <summary>Gets the optional start point.</summary>
    public PointJson? From { get; init; }

    /// <summary>Gets the optional color.</summary>
    public ColorValueJson? Color { get; init; }
}

/// <summary>The module of <see cref="PlaceOperation"/>.</summary>
internal sealed class PlaceModule : IOperationModule
{
    private static readonly OperationDescriptor[] s_operations =
    [
        new OperationDescriptor<PlaceOperation>(
            "place", "Values", OperationFlags.None, PlaceJsonContext.Default.PlaceOperation, Schema, static (_, _) => { }, static (_, _) => { }),
    ];

    /// <inheritdoc/>
    public string Name => "PowerSharp.Tests.Place";

    /// <inheritdoc/>
    public IReadOnlyList<OperationDescriptor> Operations => s_operations;

    private static JsonElement Schema()
    {
        return JsonElement.Parse("""{"type":"object"}""");
    }
}

/// <summary>The source-generated context of <see cref="PlaceOperation"/>: nothing but the operation is listed, the values come with their converters.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PlaceOperation))]
[JsonSerializable(typeof(LengthJson))]
[JsonSerializable(typeof(ColorValueJson))]
internal sealed partial class PlaceJsonContext : JsonSerializerContext;
