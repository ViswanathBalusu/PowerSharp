// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Collections.Generic;
using System.Text.Json;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Arrangement;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>What the <c>snap</c> member of the shape operations does (spec 09 FR-SHP-238): one engine for all of them.</summary>
internal static class SnapOperations
{
    /// <summary>Tells whether an operation asks to snap: a <c>snap</c> object asks unless it says <c>enabled: false</c>.</summary>
    public static bool Wanted(SnapJson? snap)
    {
        return snap is not null && snap.Enabled != false;
    }

    public static void Validate(SnapJson? snap, ValidationContext context, Length slideWidth)
    {
        if (snap?.Tolerance is { } tolerance && tolerance.TryResolve(context, "/snap/tolerance", slideWidth, out Length length))
        {
            _ = context.CheckRange(length, Length.Zero, Length.MaxCoordinate, "/snap/tolerance");
        }
    }

    public static long Tolerance(SnapJson snap, Length slideWidth)
    {
        return snap.Tolerance?.Resolve(slideWidth).Emu ?? SnapSolver.DefaultTolerance;
    }

    /// <summary>Puts the guides that were used into the data of the result: <c>{"guides":[{"axis","kind","at","refs"}]}</c>, <c>at</c> in EMU.</summary>
    public static void Report(ApplyContext context, IReadOnlyList<GuideLine> guides)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("guides");
            foreach (GuideLine guide in guides)
            {
                writer.WriteStartObject();
                writer.WriteString("axis", guide.Axis == GuideAxis.X ? "x" : "y");
                writer.WriteString("kind", guide.Kind switch
                {
                    GuideKind.Edge => "edge",
                    GuideKind.Center => "center",
                    GuideKind.SlideEdge => "slideEdge",
                    GuideKind.SlideCenter => "slideCenter",
                    _ => "equalSpacing",
                });
                writer.WriteNumber("at", guide.Coordinate);
                writer.WriteStartArray("refs");
                foreach (Shape shape in guide.Refs)
                {
                    if (ElementRef.TryOf(shape, out ElementRef? reference))
                    {
                        writer.WriteStringValue(reference.ToString());
                    }
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        using var document = JsonDocument.Parse(buffer.WrittenMemory);
        context.ReportData(document.RootElement.Clone());
    }
}
