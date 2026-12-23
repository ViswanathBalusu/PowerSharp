// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>Sets or removes locks of a shape; a lock that is not listed stays as it is (spec 09 section 12.3, FR-SHP-432).</summary>
public sealed record SetLocksOperation() : DeckOperation("setLocks")
{
    /// <summary>Gets the ref of the shape.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the locks by name, such as <c>move</c> or <c>resize</c>: <see langword="true"/> locks, <see langword="false"/> unlocks.</summary>
    public required IReadOnlyDictionary<string, bool> Locks { get; init; }
}

internal static class LockOperations
{
    public static void Validate(SetLocksOperation operation, ValidationContext context)
    {
        if (!context.TryResolveTarget(operation.Target, "/target", out Shape? shape))
        {
            return;
        }

        if (operation.Locks.Count == 0)
        {
            context.Report(PsaCodes.SchemaViolation, "/locks", "locks is empty.", ElementRef.Of(shape).ToString(), ["one or more lock names"], "none", "Give locks as an object such as { \"move\": true }.");
            return;
        }

        foreach (string name in operation.Locks.Keys.Order(StringComparer.Ordinal))
        {
            if (FlagOf(name) is not { } flag || (shape.SupportedLocks & flag) == 0)
            {
                _ = ShapeOperationErrors.Report(
                    context, "/locks/" + name, ShapeOperationErrors.LockNotApplicable(name, shape.Kind.ToString(), NamesOf(shape.SupportedLocks)), ElementRef.Of(shape).ToString());
            }
        }
    }

    public static void Apply(SetLocksOperation operation, ApplyContext context)
    {
        Shape shape = context.ResolveTarget<Shape>(operation.Target);
        ShapeLockFlags locks = shape.Locks;
        foreach ((string name, bool locked) in operation.Locks)
        {
            ShapeLockFlags flag = FlagOf(name)!.Value;
            locks = locked ? locks | flag : locks & ~flag;
        }

        if (locks != shape.Locks)
        {
            shape.Locks = locks;
            context.ReportChanged(ElementRef.Of(shape));
        }
    }

    // The names are the members of the flags in camel case, as spec 09 section 12.3 lists them.
    private static ShapeLockFlags? FlagOf(string name)
    {
        foreach (ShapeLockFlags flag in Enum.GetValues<ShapeLockFlags>())
        {
            if (flag != ShapeLockFlags.None && string.Equals(JsonNamingPolicy.CamelCase.ConvertName(flag.ToString()), name, StringComparison.Ordinal))
            {
                return flag;
            }
        }

        return null;
    }

    private static List<string> NamesOf(ShapeLockFlags flags)
    {
        return [.. Enum.GetValues<ShapeLockFlags>()
            .Where(flag => flag != ShapeLockFlags.None && (flags & flag) != 0)
            .Select(static flag => JsonNamingPolicy.CamelCase.ConvertName(flag.ToString()))];
    }
}
