// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>How <see cref="RerouteConnectorOperation"/> chooses sites and routes (FR-SHP-423).</summary>
public enum RerouteMode
{
    /// <summary>The nearest sites and the standard route, as PowerPoint does.</summary>
    Powerpoint,

    /// <summary>A route around other shapes; when there is none, the operation warns with <c>PSA0918</c> and reroutes as <see cref="Powerpoint"/>.</summary>
    Smart,
}

/// <summary>Reroutes connectors between the nearest connection sites of their shapes (spec 09 section 12.3, FR-SHP-423).</summary>
public sealed record RerouteConnectorOperation() : DeckOperation("rerouteConnector")
{
    /// <summary>Gets the refs of the connectors.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets how the connectors are rerouted.</summary>
    [JsonConverter(typeof(RerouteModeConverter))]
    public RerouteMode Mode { get; init; }

    /// <summary>Gets a value indicating whether move locks of the connectors are ignored.</summary>
    public bool OverrideLocks { get; init; }
}

internal sealed class RerouteModeConverter() : JsonStringEnumConverter<RerouteMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class RerouteConnectorOperations
{
    public static void Validate(RerouteConnectorOperation operation, ValidationContext context)
    {
        if (operation.Targets.Count == 0)
        {
            context.Report(PsaCodes.SchemaViolation, "/targets", "targets is empty; list the refs of one or more connectors.", null, ["one or more connector refs"], "none", "Give targets as a list of connector refs such as slide:257/shape:4.");
            return;
        }

        for (int i = 0; i < operation.Targets.Count; i++)
        {
            string pointer = "/targets/" + i.ToString(CultureInfo.InvariantCulture);
            if (context.TryResolveTarget(operation.Targets[i], pointer, out Connector? connector))
            {
                _ = ShapeTargets.CheckLock(context, connector, ShapeLockFlags.Move, "move", operation.OverrideLocks, pointer);
            }
        }
    }

    public static void Apply(RerouteConnectorOperation operation, ApplyContext context)
    {
        foreach (string target in operation.Targets)
        {
            Connector connector = context.ResolveTarget<Connector>(target);
            var changes = ConnectorChanges.Capture(context, [connector.Tree!], [connector]);
            if (operation.Mode == RerouteMode.Powerpoint)
            {
                connector.Reroute();
            }
            else if (!Rerouter.RerouteSmart(connector))
            {
                ShapeOperationErrors.Report(context, "/mode", ShapeOperationErrors.SmartRoutingFellBack("no route leads around the shapes"), target);
            }

            changes.Report(context);
        }
    }
}
