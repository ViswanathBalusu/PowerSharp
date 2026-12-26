// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

/// <summary>The SmartArt operations (spec 18 section 12.3).</summary>
internal sealed class SmartArtOperationModule : IOperationModule
{
    private SmartArtOperationModule()
    {
    }

    internal static SmartArtOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new SmartArtOperationModule());

    public string Name => "PowerSharp.SmartArt";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<AddSmartArtOperation>(
            "addSmartArt", "SmartArt", OperationFlags.None, SmartArtOperationJsonContext.Default.AddSmartArtOperation,
            static () => Schema("addSmartArt"), AddSmartArtOperations.Validate, AddSmartArtOperations.Apply),
        new OperationDescriptor<SetSmartArtNodesOperation>(
            "setSmartArtNodes", "SmartArt", OperationFlags.Destructive, SmartArtOperationJsonContext.Default.SetSmartArtNodesOperation,
            static () => Schema("setSmartArtNodes"), SetSmartArtNodesOperations.Validate, SetSmartArtNodesOperations.Apply),
        new OperationDescriptor<SetSmartArtStyleOperation>(
            "setSmartArtStyle", "SmartArt", OperationFlags.Idempotent, SmartArtOperationJsonContext.Default.SetSmartArtStyleOperation,
            static () => Schema("setSmartArtStyle"), SetSmartArtStyleOperations.Validate, SetSmartArtStyleOperations.Apply),
        new OperationDescriptor<SetSmartArtLayoutOperation>(
            "setSmartArtLayout", "SmartArt", OperationFlags.Idempotent, SmartArtOperationJsonContext.Default.SetSmartArtLayoutOperation,
            static () => Schema("setSmartArtLayout"), SetSmartArtLayoutOperations.Validate, SetSmartArtLayoutOperations.Apply),
        new OperationDescriptor<SetSmartArtBackgroundOperation>(
            "setSmartArtBackground", "SmartArt", OperationFlags.Idempotent, SmartArtOperationJsonContext.Default.SetSmartArtBackgroundOperation,
            static () => Schema("setSmartArtBackground"), SetSmartArtBackgroundOperations.Validate, SetSmartArtBackgroundOperations.Apply),
        new OperationDescriptor<SetSmartArtReversedOperation>(
            "setSmartArtReversed", "SmartArt", OperationFlags.Idempotent, SmartArtOperationJsonContext.Default.SetSmartArtReversedOperation,
            static () => Schema("setSmartArtReversed"), SetSmartArtReversedOperations.Validate, SetSmartArtReversedOperations.Apply),
        new OperationDescriptor<AddSmartArtNodeOperation>(
            "addSmartArtNode", "SmartArt", OperationFlags.None, SmartArtOperationJsonContext.Default.AddSmartArtNodeOperation,
            static () => Schema("addSmartArtNode"), AddSmartArtNodeOperations.Validate, AddSmartArtNodeOperations.Apply),
        new OperationDescriptor<DeleteSmartArtNodeOperation>(
            "deleteSmartArtNode", "SmartArt", OperationFlags.Destructive, SmartArtOperationJsonContext.Default.DeleteSmartArtNodeOperation,
            static () => Schema("deleteSmartArtNode"), DeleteSmartArtNodeOperations.Validate, DeleteSmartArtNodeOperations.Apply),
        new OperationDescriptor<MoveSmartArtNodeOperation>(
            "moveSmartArtNode", "SmartArt", OperationFlags.None, SmartArtOperationJsonContext.Default.MoveSmartArtNodeOperation,
            static () => Schema("moveSmartArtNode"), MoveSmartArtNodeOperations.Validate, MoveSmartArtNodeOperations.Apply),
        new OperationDescriptor<PromoteSmartArtNodeOperation>(
            "promoteSmartArtNode", "SmartArt", OperationFlags.None, SmartArtOperationJsonContext.Default.PromoteSmartArtNodeOperation,
            static () => Schema("promoteSmartArtNode"), PromoteSmartArtNodeOperations.Validate, PromoteSmartArtNodeOperations.Apply),
        new OperationDescriptor<DemoteSmartArtNodeOperation>(
            "demoteSmartArtNode", "SmartArt", OperationFlags.None, SmartArtOperationJsonContext.Default.DemoteSmartArtNodeOperation,
            static () => Schema("demoteSmartArtNode"), DemoteSmartArtNodeOperations.Validate, DemoteSmartArtNodeOperations.Apply),
        new OperationDescriptor<SetSmartArtNodeAssistantOperation>(
            "setSmartArtNodeAssistant", "SmartArt", OperationFlags.Idempotent, SmartArtOperationJsonContext.Default.SetSmartArtNodeAssistantOperation,
            static () => Schema("setSmartArtNodeAssistant"), SetSmartArtNodeAssistantOperations.Validate, SetSmartArtNodeAssistantOperations.Apply),
        new OperationDescriptor<SetSmartArtNodeTextOperation>(
            "setSmartArtNodeText", "SmartArt", OperationFlags.Idempotent, SmartArtOperationJsonContext.Default.SetSmartArtNodeTextOperation,
            static () => Schema("setSmartArtNodeText"), SetSmartArtNodeTextOperations.Validate, SetSmartArtNodeTextOperations.Apply),
        new OperationDescriptor<SetSmartArtNodeFormatOperation>(
            "setSmartArtNodeFormat", "SmartArt", OperationFlags.Idempotent, SmartArtOperationJsonContext.Default.SetSmartArtNodeFormatOperation,
            static () => Schema("setSmartArtNodeFormat"), SetSmartArtNodeFormatOperations.Validate, SetSmartArtNodeFormatOperations.Apply),
        new OperationDescriptor<ConvertSmartArtToShapesOperation>(
            "convertSmartArtToShapes", "SmartArt", OperationFlags.Destructive, SmartArtOperationJsonContext.Default.ConvertSmartArtToShapesOperation,
            static () => Schema("convertSmartArtToShapes"), ConvertSmartArtToShapesOperations.Validate, ConvertSmartArtToShapesOperations.Apply),
        new OperationDescriptor<ConvertTextToSmartArtOperation>(
            "convertTextToSmartArt", "SmartArt", OperationFlags.Destructive, SmartArtOperationJsonContext.Default.ConvertTextToSmartArtOperation,
            static () => Schema("convertTextToSmartArt"), ConvertTextToSmartArtOperations.Validate, ConvertTextToSmartArtOperations.Apply),
        new OperationDescriptor<ConvertSmartArtToTextOperation>(
            "convertSmartArtToText", "SmartArt", OperationFlags.Destructive, SmartArtOperationJsonContext.Default.ConvertSmartArtToTextOperation,
            static () => Schema("convertSmartArtToText"), ConvertSmartArtToTextOperations.Validate, ConvertSmartArtToTextOperations.Apply),
        new OperationDescriptor<RefreshSmartArtDrawingOperation>(
            "refreshSmartArtDrawing", "SmartArt", OperationFlags.Idempotent, SmartArtOperationJsonContext.Default.RefreshSmartArtDrawingOperation,
            static () => Schema("refreshSmartArtDrawing"), RefreshSmartArtDrawingOperations.Validate, RefreshSmartArtDrawingOperations.Apply),
        new OperationDescriptor<SetOrgChartBranchOperation>(
            "setOrgChartBranch", "SmartArt", OperationFlags.Idempotent, SmartArtOperationJsonContext.Default.SetOrgChartBranchOperation,
            static () => Schema("setOrgChartBranch"), SetOrgChartBranchOperations.Validate, SetOrgChartBranchOperations.Apply),
        new OperationDescriptor<SetSmartArtNodePictureOperation>(
            "setSmartArtNodePicture", "SmartArt", OperationFlags.Idempotent, SmartArtOperationJsonContext.Default.SetSmartArtNodePictureOperation,
            static () => Schema("setSmartArtNodePicture"), SetSmartArtNodePictureOperations.Validate, SetSmartArtNodePictureOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AddSmartArtOperation))]
[JsonSerializable(typeof(SetSmartArtNodesOperation))]
[JsonSerializable(typeof(SetSmartArtStyleOperation))]
[JsonSerializable(typeof(SetSmartArtLayoutOperation))]
[JsonSerializable(typeof(SetSmartArtReversedOperation))]
[JsonSerializable(typeof(SetSmartArtBackgroundOperation))]
[JsonSerializable(typeof(AddSmartArtNodeOperation))]
[JsonSerializable(typeof(DeleteSmartArtNodeOperation))]
[JsonSerializable(typeof(MoveSmartArtNodeOperation))]
[JsonSerializable(typeof(PromoteSmartArtNodeOperation))]
[JsonSerializable(typeof(DemoteSmartArtNodeOperation))]
[JsonSerializable(typeof(SetSmartArtNodeAssistantOperation))]
[JsonSerializable(typeof(SetSmartArtNodeTextOperation))]
[JsonSerializable(typeof(SetSmartArtNodeFormatOperation))]
[JsonSerializable(typeof(SetSmartArtNodePictureOperation))]
[JsonSerializable(typeof(SetOrgChartBranchOperation))]
[JsonSerializable(typeof(ConvertSmartArtToShapesOperation))]
[JsonSerializable(typeof(RefreshSmartArtDrawingOperation))]
[JsonSerializable(typeof(ConvertTextToSmartArtOperation))]
[JsonSerializable(typeof(ConvertSmartArtToTextOperation))]
internal sealed partial class SmartArtOperationJsonContext : JsonSerializerContext;

internal static class SmartArtSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            new(typeof(AddSmartArtOperation), null, """{ "examples": [ { "op": "addSmartArt", "target": "slide:256", "layout": "BasicProcess", "bounds": { "x": "10%", "y": "20%", "width": "80%", "height": "60%" }, "nodes": [ { "text": "Plan" }, { "text": "Build" } ] } ] }"""),
            new(typeof(SetSmartArtNodesOperation), null, """{ "examples": [ { "op": "setSmartArtNodes", "target": "slide:256/shape:2", "nodes": [ { "text": "Plan", "id": 4 }, { "text": "Ship" } ] } ] }"""),
            new(typeof(SetSmartArtStyleOperation), null, """{ "examples": [ { "op": "setSmartArtStyle", "target": "slide:256/shape:2", "colorStyle": "DarkFill" } ] }"""),
            new(typeof(SetSmartArtLayoutOperation), null, """{ "examples": [ { "op": "setSmartArtLayout", "target": "slide:256/shape:2", "layout": "VerticalBulletList" } ] }"""),
            new(typeof(SetSmartArtBackgroundOperation), null, """{ "examples": [ { "op": "setSmartArtBackground", "target": "slide:256/shape:2", "fill": "accent1" } ] }"""),
            new(typeof(SetSmartArtReversedOperation), null, """{ "examples": [ { "op": "setSmartArtReversed", "target": "slide:256/shape:2", "reversed": true } ] }"""),
            new(typeof(AddSmartArtNodeOperation), null, """{ "examples": [ { "op": "addSmartArtNode", "target": "slide:256/shape:2", "text": "Review" } ] }"""),
            new(typeof(DeleteSmartArtNodeOperation), null, """{ "examples": [ { "op": "deleteSmartArtNode", "target": "slide:256/shape:2/node:4", "mode": "promoteChildren" } ] }"""),
            new(typeof(MoveSmartArtNodeOperation), null, """{ "examples": [ { "op": "moveSmartArtNode", "target": "slide:256/shape:2/node:4", "parent": "slide:256/shape:2", "position": 0 } ] }"""),
            new(typeof(PromoteSmartArtNodeOperation), null, """{ "examples": [ { "op": "promoteSmartArtNode", "target": "slide:256/shape:2/node:4" } ] }"""),
            new(typeof(DemoteSmartArtNodeOperation), null, """{ "examples": [ { "op": "demoteSmartArtNode", "target": "slide:256/shape:2/node:4" } ] }"""),
            new(typeof(SetSmartArtNodeAssistantOperation), null, """{ "examples": [ { "op": "setSmartArtNodeAssistant", "target": "slide:256/shape:2/node:4", "isAssistant": true } ] }"""),
            new(typeof(SetSmartArtNodeTextOperation), null, """{ "examples": [ { "op": "setSmartArtNodeText", "target": "slide:256/shape:2/node:4", "text": "Design" } ] }"""),
            new(typeof(SetSmartArtNodeFormatOperation), null, """{ "examples": [ { "op": "setSmartArtNodeFormat", "target": "slide:256/shape:2/node:4", "geometry": "ellipse" } ] }"""),
            new(typeof(ConvertSmartArtToShapesOperation), null, """{ "examples": [ { "op": "convertSmartArtToShapes", "target": "slide:256/shape:2" } ] }"""),
            new(typeof(ConvertTextToSmartArtOperation), null, """{ "examples": [ { "op": "convertTextToSmartArt", "target": "slide:256/shape:2", "layout": "auto" } ] }"""),
            new(typeof(ConvertSmartArtToTextOperation), null, """{ "examples": [ { "op": "convertSmartArtToText", "target": "slide:256/shape:2" } ] }"""),
            new(typeof(RefreshSmartArtDrawingOperation), null, """{ "examples": [ { "op": "refreshSmartArtDrawing", "target": "deck" } ] }"""),
            new(typeof(SetOrgChartBranchOperation), null, """{ "examples": [ { "op": "setOrgChartBranch", "target": "slide:256/shape:2/node:4", "branch": "bothHanging" } ] }"""),
            new(typeof(SetSmartArtNodePictureOperation), null, """{ "examples": [ { "op": "setSmartArtNodePicture", "target": "slide:256/shape:2/node:4", "image": { "path": "person.png" } } ] }"""),
        ];

        return SchemaConstraints.Create([.. core.Definitions], [.. core.Constraints, .. constraints]);
    }
}
