// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations.Vba;

/// <summary>The operations on the macros of a deck (spec 33 section 12.2). None of them runs code.</summary>
internal sealed class VbaOperationModule : IOperationModule
{
    // What the host answers when a person refuses a change of macros (FR-VBA-202).
    private const string Denied = "PSA3303";

    private const OperationFlags Reads = OperationFlags.ReadOnly | OperationFlags.Idempotent;
    private const OperationFlags Changes = OperationFlags.Destructive | OperationFlags.Idempotent;

    private VbaOperationModule()
    {
    }

    internal static VbaOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new VbaOperationModule());

    public string Name => "PowerSharp.Vba";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<DescribeMacrosOperation>(
            "describeMacros", "Vba", Reads, VbaOperationJsonContext.Default.DescribeMacrosOperation, static () => Schema("describeMacros"), MacroOperations.Accept, MacroOperations.ApplyDescribe),
        new OperationDescriptor<AnalyzeMacrosOperation>(
            "analyzeMacros", "Vba", Reads, VbaOperationJsonContext.Default.AnalyzeMacrosOperation, static () => Schema("analyzeMacros"), MacroOperations.Accept, MacroOperations.ApplyAnalyze),
        new OperationDescriptor<GetMacroSourceOperation>(
            "getMacroSource", "Vba", Reads, VbaOperationJsonContext.Default.GetMacroSourceOperation, static () => Schema("getMacroSource"), MacroOperations.ValidateGet, MacroOperations.ApplyGet),
        new OperationDescriptor<SetMacroSourceOperation>(
            "setMacroSource", "Vba", Changes, VbaOperationJsonContext.Default.SetMacroSourceOperation,
            static () => Schema("setMacroSource"), MacroOperations.ValidateSet, MacroOperations.ApplySet) { ApprovalDenied = Denied },
        new OperationDescriptor<RemoveModuleOperation>(
            "removeModule", "Vba", OperationFlags.Destructive, VbaOperationJsonContext.Default.RemoveModuleOperation,
            static () => Schema("removeModule"), MacroOperations.ValidateRemoveModule, MacroOperations.ApplyRemoveModule) { ApprovalDenied = Denied },
        new OperationDescriptor<RemoveVbaProjectOperation>(
            "removeVbaProject", "Vba", Changes, VbaOperationJsonContext.Default.RemoveVbaProjectOperation,
            static () => Schema("removeVbaProject"), MacroOperations.Accept, MacroOperations.ApplyRemoveProject) { ApprovalDenied = Denied },
        new OperationDescriptor<SetMacroReferenceOperation>(
            "setMacroReference", "Vba", Changes, VbaOperationJsonContext.Default.SetMacroReferenceOperation,
            static () => Schema("setMacroReference"), MacroOperations.ValidateSetReference, MacroOperations.ApplySetReference) { ApprovalDenied = Denied },
        new OperationDescriptor<RemoveMacroReferenceOperation>(
            "removeMacroReference", "Vba", OperationFlags.Destructive, VbaOperationJsonContext.Default.RemoveMacroReferenceOperation,
            static () => Schema("removeMacroReference"), MacroOperations.ValidateRemoveReference, MacroOperations.ApplyRemoveReference) { ApprovalDenied = Denied },
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(DescribeMacrosOperation))]
[JsonSerializable(typeof(AnalyzeMacrosOperation))]
[JsonSerializable(typeof(GetMacroSourceOperation))]
[JsonSerializable(typeof(SetMacroSourceOperation))]
[JsonSerializable(typeof(RemoveModuleOperation))]
[JsonSerializable(typeof(RemoveVbaProjectOperation))]
[JsonSerializable(typeof(SetMacroReferenceOperation))]
[JsonSerializable(typeof(RemoveMacroReferenceOperation))]
internal sealed partial class VbaOperationJsonContext : JsonSerializerContext;

/// <summary>What the schemas of the operations say beyond their types.</summary>
internal static class VbaSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            new(typeof(DescribeMacrosOperation), null, """{ "examples": [ { "op": "describeMacros" } ] }"""),
            new(typeof(AnalyzeMacrosOperation), null, """{ "examples": [ { "op": "analyzeMacros" } ] }"""),
            new(typeof(GetMacroSourceOperation), null, """{ "examples": [ { "op": "getMacroSource", "module": "Module1" } ] }"""),
            new(typeof(GetMacroSourceOperation), "module", """{ "minLength": 1, "description": "A name from describeMacros." }"""),
            new(typeof(SetMacroSourceOperation), null, """{ "examples": [ { "op": "setMacroSource", "module": "Module1", "source": "Sub Hello()\nEnd Sub\n", "kind": "standard" } ] }"""),
            new(typeof(SetMacroSourceOperation), "module", """{ "minLength": 1 }"""),
            new(typeof(SetMacroSourceOperation), "source", """{ "minLength": 1, "description": "The whole module. Attribute lines may be left out." }"""),
            new(typeof(SetMacroSourceOperation), "kind", """{ "enum": [ "standard", "class", null ], "description": "Only to add a module." }"""),
            new(typeof(RemoveModuleOperation), null, """{ "examples": [ { "op": "removeModule", "module": "Module1" } ] }"""),
            new(typeof(RemoveModuleOperation), "module", """{ "minLength": 1 }"""),
            new(typeof(RemoveVbaProjectOperation), null, """{ "examples": [ { "op": "removeVbaProject" } ] }"""),
            new(typeof(SetMacroReferenceOperation), null, """{ "examples": [ { "op": "setMacroReference", "name": "stdole", "libId": "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#stdole2.tlb#OLE Automation" } ] }"""),
            new(typeof(SetMacroReferenceOperation), "name", """{ "minLength": 1 }"""),
            new(typeof(SetMacroReferenceOperation), "libId", """{ "description": "A type library, as [MS-OVBA] 2.1.1.8 writes it." }"""),
            new(typeof(SetMacroReferenceOperation), "libIdAbsolute", """{ "description": "Another project by absolute path; needs libIdRelative too." }"""),
            new(typeof(RemoveMacroReferenceOperation), null, """{ "examples": [ { "op": "removeMacroReference", "name": "stdole" } ] }"""),
            new(typeof(RemoveMacroReferenceOperation), "name", """{ "minLength": 1 }"""),
        ];

        return SchemaConstraints.Create([.. core.Definitions], [.. core.Constraints, .. constraints]);
    }
}
