// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>The shape operations of spec 09 section 12.3.</summary>
internal sealed class ShapeOperationModule : IOperationModule
{
    private ShapeOperationModule()
    {
    }

    internal static ShapeOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new ShapeOperationModule());

    public string Name => "PowerSharp.Shapes";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<AddShapeOperation>(
            "addShape", "Shapes", OperationFlags.None, ShapeOperationJsonContext.Default.AddShapeOperation,
            static () => Schema("addShape"), AddShapeOperations.Validate, AddShapeOperations.Apply),
        new OperationDescriptor<DuplicateShapeOperation>(
            "duplicateShape", "Shapes", OperationFlags.None, ShapeOperationJsonContext.Default.DuplicateShapeOperation,
            static () => Schema("duplicateShape"), DuplicateShapeOperations.Validate, DuplicateShapeOperations.Apply),
        new OperationDescriptor<SetZOrderOperation>(
            "setZOrder", "Shapes", OperationFlags.None, ShapeOperationJsonContext.Default.SetZOrderOperation,
            static () => Schema("setZOrder"), ZOrderOperations.Validate, ZOrderOperations.Apply),
        new OperationDescriptor<SetRotationOperation>(
            "setRotation", "Shapes", OperationFlags.None, ShapeOperationJsonContext.Default.SetRotationOperation,
            static () => Schema("setRotation"), RotationOperations.Validate, RotationOperations.Apply),
        new OperationDescriptor<SetFlipOperation>(
            "setFlip", "Shapes", OperationFlags.None, ShapeOperationJsonContext.Default.SetFlipOperation,
            static () => Schema("setFlip"), FlipOperations.Validate, FlipOperations.Apply),
        new OperationDescriptor<AlignShapesOperation>(
            "alignShapes", "Shapes", OperationFlags.Idempotent, ShapeOperationJsonContext.Default.AlignShapesOperation,
            static () => Schema("alignShapes"), AlignOperations.Validate, AlignOperations.Apply),
        new OperationDescriptor<DistributeShapesOperation>(
            "distributeShapes", "Shapes", OperationFlags.None, ShapeOperationJsonContext.Default.DistributeShapesOperation,
            static () => Schema("distributeShapes"), DistributeOperations.Validate, DistributeOperations.Apply),
        new OperationDescriptor<GroupOperation>(
            "group", "Shapes", OperationFlags.None, ShapeOperationJsonContext.Default.GroupOperation,
            static () => Schema("group"), GroupOperations.Validate, GroupOperations.Apply),
        new OperationDescriptor<UngroupOperation>(
            "ungroup", "Shapes", OperationFlags.None, ShapeOperationJsonContext.Default.UngroupOperation,
            static () => Schema("ungroup"), UngroupOperations.Validate, UngroupOperations.Apply),
        new OperationDescriptor<DeleteElementOperation>(
            "deleteElement", "Shapes", OperationFlags.Destructive, ShapeOperationJsonContext.Default.DeleteElementOperation,
            static () => Schema("deleteElement"), DeleteShapeApplier.Validate, DeleteShapeApplier.Apply),
        new OperationDescriptor<SetBoundsOperation>(
            "setBounds", "Shapes", OperationFlags.Idempotent, ShapeOperationJsonContext.Default.SetBoundsOperation,
            static () => Schema("setBounds"), SetBoundsOperations.Validate, SetBoundsOperations.Apply),
        new OperationDescriptor<SetGeometryOperation>(
            "setGeometry", "Shapes", OperationFlags.Idempotent, ShapeOperationJsonContext.Default.SetGeometryOperation,
            static () => Schema("setGeometry"), SetGeometryOperations.Validate, SetGeometryOperations.Apply),
        new OperationDescriptor<SetCustomGeometryOperation>(
            "setCustomGeometry", "Shapes", OperationFlags.Idempotent, ShapeOperationJsonContext.Default.SetCustomGeometryOperation,
            static () => Schema("setCustomGeometry"), SetCustomGeometryOperations.Validate, SetCustomGeometryOperations.Apply),
        new OperationDescriptor<ConnectShapesOperation>(
            "connectShapes", "Shapes", OperationFlags.None, ShapeOperationJsonContext.Default.ConnectShapesOperation,
            static () => Schema("connectShapes"), ConnectShapesOperations.Validate, ConnectShapesOperations.Apply),
        new OperationDescriptor<RerouteConnectorOperation>(
            "rerouteConnector", "Shapes", OperationFlags.Idempotent, ShapeOperationJsonContext.Default.RerouteConnectorOperation,
            static () => Schema("rerouteConnector"), RerouteConnectorOperations.Validate, RerouteConnectorOperations.Apply),
        new OperationDescriptor<SetAltTextOperation>(
            "setAltText", "Shapes", OperationFlags.Idempotent, ShapeOperationJsonContext.Default.SetAltTextOperation,
            static () => Schema("setAltText"), AltTextOperations.Validate, AltTextOperations.Apply),
        new OperationDescriptor<SetDecorativeOperation>(
            "setDecorative", "Shapes", OperationFlags.Idempotent, ShapeOperationJsonContext.Default.SetDecorativeOperation,
            static () => Schema("setDecorative"), DecorativeOperations.Validate, DecorativeOperations.Apply),
        new OperationDescriptor<SetShapeNameOperation>(
            "setShapeName", "Shapes", OperationFlags.Idempotent, ShapeOperationJsonContext.Default.SetShapeNameOperation,
            static () => Schema("setShapeName"), ShapeNameOperations.Validate, ShapeNameOperations.Apply),
        new OperationDescriptor<SetHiddenOperation>(
            "setHidden", "Shapes", OperationFlags.Idempotent, ShapeOperationJsonContext.Default.SetHiddenOperation,
            static () => Schema("setHidden"), HiddenOperations.Validate, HiddenOperations.Apply),
        new OperationDescriptor<SetLocksOperation>(
            "setLocks", "Shapes", OperationFlags.Idempotent, ShapeOperationJsonContext.Default.SetLocksOperation,
            static () => Schema("setLocks"), LockOperations.Validate, LockOperations.Apply),
        new OperationDescriptor<SetHyperlinkOperation>(
            "setHyperlink", "Shapes", OperationFlags.Idempotent, ShapeOperationJsonContext.Default.SetHyperlinkOperation,
            static () => Schema("setHyperlink"), SetShapeHyperlinkApplier.Validate, SetShapeHyperlinkApplier.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

/// <summary>What the shape operations share: resolving targets, their common parent and their locks.</summary>
internal static class ShapeTargets
{
    /// <summary>Resolves the targets, which must be distinct shapes of one parent; <see langword="null"/> after reporting what is wrong.</summary>
    public static List<Shape>? Resolve(ValidationContext context, IReadOnlyList<string>? targets)
    {
        if (targets is null || targets.Count == 0)
        {
            context.Report(PsaCodes.SchemaViolation, "/targets", "targets is empty; list the refs of one or more shapes.", null, ["one or more shape refs"], "none", "Give targets as a list of shape refs such as slide:257/shape:4.");
            return null;
        }

        var shapes = new List<Shape>(targets.Count);
        var seen = new HashSet<Shape>(ReferenceEqualityComparer.Instance);
        bool failed = false;
        for (int i = 0; i < targets.Count; i++)
        {
            string pointer = "/targets/" + i.ToString(CultureInfo.InvariantCulture);
            if (!context.TryResolveTarget(targets[i], pointer, out Shape? shape))
            {
                failed = true;
            }
            else if (!seen.Add(shape))
            {
                context.Report(PsaCodes.ValueOutOfRange, pointer, "The shape is listed twice in targets.", ElementRef.Of(shape).ToString(), ["distinct shapes"], null, "List each shape once.");
                failed = true;
            }
            else
            {
                shapes.Add(shape);
            }
        }

        if (failed)
        {
            return null;
        }

        for (int i = 1; i < shapes.Count; i++)
        {
            if (!ReferenceEquals(shapes[i].Parent, shapes[0].Parent))
            {
                var pairs = new List<(string, string)>(shapes.Count);
                foreach (Shape shape in shapes)
                {
                    pairs.Add((ElementRef.Of(shape).ToString(), ParentName(shape)));
                }

                _ = ShapeOperationErrors.Report(context, "/targets", ShapeOperationErrors.DifferentParents(pairs));
                return null;
            }
        }

        return shapes;
    }

    /// <summary>Returns the shapes of the targets of a validated operation.</summary>
    public static List<Shape> Of(ApplyContext context, IReadOnlyList<string> targets)
    {
        var shapes = new List<Shape>(targets.Count);
        foreach (string target in targets)
        {
            shapes.Add(context.ResolveTarget<Shape>(target));
        }

        return shapes;
    }

    /// <summary>Returns the collection that holds a shape: its z-order.</summary>
    public static ShapeCollection SiblingsOf(Shape shape)
    {
        return shape.Parent is GroupShape group ? group.Shapes : shape.Tree!.Shapes;
    }

    /// <summary>Reports <c>PSA0905</c> for a locked shape and returns whether the lock forbids the change.</summary>
    public static bool CheckLock(ValidationContext context, Shape shape, ShapeLockFlags flag, string lockName, bool overrideLocks, string pointer)
    {
        if (overrideLocks || (shape.Locks & flag) == 0)
        {
            return true;
        }

        string target = ElementRef.Of(shape).ToString();
        _ = ShapeOperationErrors.Report(context, pointer, ShapeOperationErrors.ShapeLocked(lockName, target), target);
        return false;
    }

    private static string ParentName(Shape shape)
    {
        object? parent = shape.Parent is GroupShape group ? group : shape.Tree!.Parent;
        return ElementRef.TryOf(parent, out ElementRef? reference) ? reference.ToString() : shape.Tree!.DiagnosticName;
    }
}

internal sealed class ZOrderActionConverter() : JsonStringEnumConverter<ZOrderAction>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ZOrderStepConverter() : JsonStringEnumConverter<ZOrderStep>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ShapeAlignmentConverter() : JsonStringEnumConverter<ShapeAlignment>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class AlignReferenceConverter() : JsonStringEnumConverter<AlignReference>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class BoundsKindConverter() : JsonStringEnumConverter<BoundsKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class DistributeDirectionConverter() : JsonStringEnumConverter<DistributeDirection>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AddShapeOperation))]
[JsonSerializable(typeof(DuplicateShapeOperation))]
[JsonSerializable(typeof(SetZOrderOperation))]
[JsonSerializable(typeof(SetRotationOperation))]
[JsonSerializable(typeof(SetFlipOperation))]
[JsonSerializable(typeof(AlignShapesOperation))]
[JsonSerializable(typeof(DistributeShapesOperation))]
[JsonSerializable(typeof(DeleteElementOperation))]
[JsonSerializable(typeof(GroupOperation))]
[JsonSerializable(typeof(UngroupOperation))]
[JsonSerializable(typeof(SetBoundsOperation))]
[JsonSerializable(typeof(SetGeometryOperation))]
[JsonSerializable(typeof(SetCustomGeometryOperation))]
[JsonSerializable(typeof(ConnectShapesOperation))]
[JsonSerializable(typeof(RerouteConnectorOperation))]
[JsonSerializable(typeof(SetAltTextOperation))]
[JsonSerializable(typeof(SetDecorativeOperation))]
[JsonSerializable(typeof(SetShapeNameOperation))]
[JsonSerializable(typeof(SetHiddenOperation))]
[JsonSerializable(typeof(SetLocksOperation))]
[JsonSerializable(typeof(SetHyperlinkOperation))]
internal sealed partial class ShapeOperationJsonContext : JsonSerializerContext;
