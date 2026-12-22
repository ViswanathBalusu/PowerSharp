// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.AgentInterface.Operations.Objects;

/// <summary>The operations of OLE objects, zooms and ink (spec 15 section 12.3).</summary>
internal sealed class ObjectOperationModule : IOperationModule
{
    private ObjectOperationModule()
    {
    }

    internal static ObjectOperationModule Instance { get; } = new();

    public string Name => "PowerSharp.Objects";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<AddOleObjectOperation>(
            "addOleObject", "Objects", OperationFlags.None, ObjectOperationJsonContext.Default.AddOleObjectOperation,
            static () => Schema("addOleObject"), AddOleObjectOperations.Validate, AddOleObjectOperations.Apply),
        new OperationDescriptor<ReplaceOleDataOperation>(
            "replaceOleData", "Objects", OperationFlags.Destructive, ObjectOperationJsonContext.Default.ReplaceOleDataOperation,
            static () => Schema("replaceOleData"), ReplaceOleDataOperations.Validate, ReplaceOleDataOperations.Apply),
        new OperationDescriptor<SetOleDisplayOperation>(
            "setOleDisplay", "Objects", OperationFlags.Idempotent, ObjectOperationJsonContext.Default.SetOleDisplayOperation,
            static () => Schema("setOleDisplay"), SetOleDisplayOperations.Validate, SetOleDisplayOperations.Apply),
        new OperationDescriptor<AddZoomOperation>(
            "addZoom", "Objects", OperationFlags.None, ObjectOperationJsonContext.Default.AddZoomOperation,
            static () => Schema("addZoom"), AddZoomOperations.Validate, AddZoomOperations.Apply),
        new OperationDescriptor<SetZoomOptionsOperation>(
            "setZoomOptions", "Objects", OperationFlags.Idempotent, ObjectOperationJsonContext.Default.SetZoomOptionsOperation,
            static () => Schema("setZoomOptions"), SetZoomOptionsOperations.Validate, SetZoomOptionsOperations.Apply),
        new OperationDescriptor<SetZoomTargetOperation>(
            "setZoomTarget", "Objects", OperationFlags.Idempotent, ObjectOperationJsonContext.Default.SetZoomTargetOperation,
            static () => Schema("setZoomTarget"), SetZoomTargetOperations.Validate, SetZoomTargetOperations.Apply),
        new OperationDescriptor<SetSummaryZoomSectionsOperation>(
            "setSummaryZoomSections", "Objects", OperationFlags.Idempotent, ObjectOperationJsonContext.Default.SetSummaryZoomSectionsOperation,
            static () => Schema("setSummaryZoomSections"), SetSummaryZoomSectionsOperations.Validate, SetSummaryZoomSectionsOperations.Apply),
        new OperationDescriptor<AddInkOperation>(
            "addInk", "Objects", OperationFlags.None, ObjectOperationJsonContext.Default.AddInkOperation,
            static () => Schema("addInk"), AddInkOperations.Validate, AddInkOperations.Apply),
        new OperationDescriptor<SetInkBrushOperation>(
            "setInkBrush", "Objects", OperationFlags.Idempotent, ObjectOperationJsonContext.Default.SetInkBrushOperation,
            static () => Schema("setInkBrush"), SetInkBrushOperations.Validate, SetInkBrushOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(AddOleObjectOperation))]
[JsonSerializable(typeof(ReplaceOleDataOperation))]
[JsonSerializable(typeof(SetOleDisplayOperation))]
[JsonSerializable(typeof(AddZoomOperation))]
[JsonSerializable(typeof(SetZoomOptionsOperation))]
[JsonSerializable(typeof(SetZoomTargetOperation))]
[JsonSerializable(typeof(SetSummaryZoomSectionsOperation))]
[JsonSerializable(typeof(AddInkOperation))]
[JsonSerializable(typeof(SetInkBrushOperation))]
internal sealed partial class ObjectOperationJsonContext : JsonSerializerContext;
