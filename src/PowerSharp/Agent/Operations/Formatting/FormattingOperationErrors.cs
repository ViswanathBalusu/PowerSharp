// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Formatting;

/// <summary>The error codes of the formatting operations (spec 10 section 12.5) and the targets they share.</summary>
internal static class FormattingOperationErrors
{
    public const int MaxTargets = 1000;

    public static IReadOnlyList<string> Codes { get; } =
    [
        "PSA1001", "PSA1002", "PSA1003", "PSA1004", "PSA1005", "PSA1006", "PSA1007", "PSA1008", "PSA1009", "PSA1010", "PSA1011", "PSA1012", "PSA1013", "PSA1014", "PSA1015",
    ];

    public static void UnsupportedKind(ValidationContext context, string pointer, string target, Shape shape, string what, string hint)
    {
        context.Report(
            "PSA1008", pointer, PsaCodes.Format("PSA1008", "A " + shape.GetType().Name + " has no " + what + "."), target,
            ["auto shape", "connector", "picture"], shape.GetType().Name, hint);
    }

    /// <summary>Resolves the targets of an operation; each is reported when it is not a shape.</summary>
    public static bool TryTargets(ValidationContext context, IReadOnlyList<string>? targets, List<(Shape Shape, string Pointer, string Ref)> found)
    {
        if (targets is not { Count: > 0 and <= MaxTargets })
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/targets", "targets holds 1 to 1000 refs.", null, ["1 to 1000 refs"],
                (targets?.Count ?? 0).ToString(CultureInfo.InvariantCulture), "Give at least one shape ref.");
            return false;
        }

        bool valid = true;
        for (int i = 0; i < targets.Count; i++)
        {
            string pointer = "/targets/" + i.ToString(CultureInfo.InvariantCulture);
            if (context.TryResolveTarget(targets[i], pointer, out Shape? shape))
            {
                found.Add((shape, pointer, targets[i]));
            }
            else
            {
                valid = false;
            }
        }

        return valid;
    }

    /// <summary>The fill, line, effects and 3D owner of a shape that has all of them, or <see langword="null"/>.</summary>
    public static ShapeFormat? FormatOf(Shape shape)
    {
        return shape switch
        {
            AutoShape auto => auto.Format,
            Connector connector => connector.Format,
            PictureFrame picture => picture.Format,
            _ => null,
        };
    }

    public static bool IsFormattable(Shape shape)
    {
        return shape is AutoShape or Connector or PictureFrame or GroupShape;
    }

    /// <summary>The size of the box of a shape, when it is known.</summary>
    public static Size2D? BoxOf(Shape shape)
    {
        return shape.GetEffectiveFrame().Value.Extent;
    }
}
