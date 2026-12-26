// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.Security;

namespace PowerSharp.AgentInterface.Operations.Security;

/// <summary>The operations on encryption, protection, labels and signatures (spec 32 section 12.2).</summary>
internal sealed class SecurityOperationModule : IOperationModule
{
    // What the host answers when a person refuses one of these (FR-SEC-303).
    private const string Denied = "PSA3203";

    private SecurityOperationModule()
    {
    }

    internal static SecurityOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new SecurityOperationModule());

    public string Name => "PowerSharp.Security";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<SetPasswordOperation>(
            "setPassword", "Security", OperationFlags.Idempotent, SecurityOperationJsonContext.Default.SetPasswordOperation,
            static () => Schema("setPassword"), PasswordOperations.ValidateSet, PasswordOperations.ApplySet),
        new OperationDescriptor<RemovePasswordOperation>(
            "removePassword", "Security", OperationFlags.Destructive | OperationFlags.Idempotent, SecurityOperationJsonContext.Default.RemovePasswordOperation,
            static () => Schema("removePassword"), ProtectionOperations.Accept, PasswordOperations.ApplyRemove) { ApprovalDenied = Denied },
        new OperationDescriptor<SetWriteProtectionOperation>(
            "setWriteProtection", "Security", OperationFlags.Idempotent, SecurityOperationJsonContext.Default.SetWriteProtectionOperation,
            static () => Schema("setWriteProtection"), ProtectionOperations.ValidateSet, ProtectionOperations.ApplySet),
        new OperationDescriptor<RemoveWriteProtectionOperation>(
            "removeWriteProtection", "Security", OperationFlags.Destructive | OperationFlags.Idempotent, SecurityOperationJsonContext.Default.RemoveWriteProtectionOperation,
            static () => Schema("removeWriteProtection"), ProtectionOperations.Accept, ProtectionOperations.ApplyRemove) { ApprovalDenied = Denied },
        new OperationDescriptor<SetReadOnlyRecommendedOperation>(
            "setReadOnlyRecommended", "Security", OperationFlags.Idempotent, SecurityOperationJsonContext.Default.SetReadOnlyRecommendedOperation,
            static () => Schema("setReadOnlyRecommended"), ProtectionOperations.Accept, ProtectionOperations.ApplyReadOnly),
        new OperationDescriptor<SetMarkedAsFinalOperation>(
            "setMarkedAsFinal", "Security", OperationFlags.Idempotent, SecurityOperationJsonContext.Default.SetMarkedAsFinalOperation,
            static () => Schema("setMarkedAsFinal"), ProtectionOperations.Accept, ProtectionOperations.ApplyFinal),
        new OperationDescriptor<SetSensitivityLabelOperation>(
            "setSensitivityLabel", "Security", OperationFlags.Destructive | OperationFlags.Idempotent, SecurityOperationJsonContext.Default.SetSensitivityLabelOperation,
            static () => Schema("setSensitivityLabel"), LabelOperations.ValidateSet, LabelOperations.ApplySet) { ApprovalDenied = Denied },
        new OperationDescriptor<RemoveSensitivityLabelOperation>(
            "removeSensitivityLabel", "Security", OperationFlags.Destructive, SecurityOperationJsonContext.Default.RemoveSensitivityLabelOperation,
            static () => Schema("removeSensitivityLabel"), LabelOperations.ValidateRemove, LabelOperations.ApplyRemove) { ApprovalDenied = Denied },
        new OperationDescriptor<SignPresentationOperation>(
            "signPresentation", "Security", OperationFlags.Destructive, SecurityOperationJsonContext.Default.SignPresentationOperation,
            static () => Schema("signPresentation"), SignatureOperations.ValidateSign, SignatureOperations.ApplySign) { ApprovalDenied = Denied },
        new OperationDescriptor<RemoveSignaturesOperation>(
            "removeSignatures", "Security", OperationFlags.Destructive, SecurityOperationJsonContext.Default.RemoveSignaturesOperation,
            static () => Schema("removeSignatures"), SignatureOperations.ValidateRemove, SignatureOperations.ApplyRemove) { ApprovalDenied = Denied },
        new OperationDescriptor<VerifySignaturesOperation>(
            "verifySignatures", "Security", OperationFlags.ReadOnly | OperationFlags.Idempotent, SecurityOperationJsonContext.Default.VerifySignaturesOperation,
            static () => Schema("verifySignatures"), ProtectionOperations.Accept, SignatureOperations.ApplyVerify),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SetPasswordOperation))]
[JsonSerializable(typeof(RemovePasswordOperation))]
[JsonSerializable(typeof(SetWriteProtectionOperation))]
[JsonSerializable(typeof(RemoveWriteProtectionOperation))]
[JsonSerializable(typeof(SetReadOnlyRecommendedOperation))]
[JsonSerializable(typeof(SetMarkedAsFinalOperation))]
[JsonSerializable(typeof(SetSensitivityLabelOperation))]
[JsonSerializable(typeof(RemoveSensitivityLabelOperation))]
[JsonSerializable(typeof(SignPresentationOperation))]
[JsonSerializable(typeof(RemoveSignaturesOperation))]
[JsonSerializable(typeof(VerifySignaturesOperation))]
internal sealed partial class SecurityOperationJsonContext : JsonSerializerContext;

/// <summary>What the schemas of the operations say beyond their types.</summary>
internal static class SecuritySchemaConstraints
{
    private const string Guid = """{ "minLength": 1, "description": "A GUID that the administrator of the labels gives." }""";

    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        // The parts of the constants that a type does not already say.
        const string Secret = """{ "minLength": 1, "maxLength": 256, "description": "The name of a secret that the host holds. Never the secret itself." }""";
        string hashes = Names(PasswordOperations.Hashes, "sha512 when absent.");
        SchemaConstraint[] constraints =
        [
            new(typeof(SetPasswordOperation), null, """{ "examples": [ { "op": "setPassword", "secretRef": "deck-password" } ] }"""),
            new(typeof(SetPasswordOperation), "secretRef", Secret),
            new(typeof(SetPasswordOperation), "kind", Names(PasswordOperations.Kinds, "agile when absent; a binary PowerPoint file has only rc4CryptoApi, which is weak. Not for OpenDocument.")),
            new(typeof(SetPasswordOperation), "hash", hashes),
            new(typeof(SetPasswordOperation), "keyBits", """{ "enum": [ 128, 192, 256, null ], "description": "256 when absent." }"""),
            new(typeof(SetPasswordOperation), "spinCount", $$"""{ "minimum": {{EncryptionSettings.MinSpinCount.ToString(CultureInfo.InvariantCulture)}}, "maximum": {{EncryptionSettings.MaxSpinCount.ToString(CultureInfo.InvariantCulture)}}, "description": "100000 when absent; fewer is weak." }"""),
            new(typeof(SetPasswordOperation), "encryptDocumentProperties", """{ "description": "Only for a binary PowerPoint file." }"""),
            new(typeof(SetPasswordOperation), "allowWeak", """{ "description": "Accept a weak encryption." }"""),
            new(typeof(RemovePasswordOperation), null, """{ "examples": [ { "op": "removePassword" } ] }"""),
            new(typeof(SetWriteProtectionOperation), null, """{ "examples": [ { "op": "setWriteProtection", "secretRef": "edit-password" } ] }"""),
            new(typeof(SetWriteProtectionOperation), "secretRef", Secret),
            new(typeof(SetWriteProtectionOperation), "hash", hashes),
            new(typeof(SetWriteProtectionOperation), "spinCount", $$"""{ "minimum": {{EncryptionSettings.MinSpinCount.ToString(CultureInfo.InvariantCulture)}}, "maximum": {{EncryptionSettings.MaxSpinCount.ToString(CultureInfo.InvariantCulture)}}, "description": "100000 when absent; fewer is weak." }"""),
            new(typeof(SetWriteProtectionOperation), "allowWeak", """{ "description": "Accept a low spin count." }"""),
            new(typeof(RemoveWriteProtectionOperation), null, """{ "examples": [ { "op": "removeWriteProtection" } ] }"""),
            new(typeof(SetReadOnlyRecommendedOperation), null, """{ "examples": [ { "op": "setReadOnlyRecommended", "value": true } ] }"""),
            new(typeof(SetMarkedAsFinalOperation), null, """{ "examples": [ { "op": "setMarkedAsFinal", "value": true } ] }"""),
            new(typeof(SetSensitivityLabelOperation), null, """{ "examples": [ { "op": "setSensitivityLabel", "labelId": "2096f6a2-d2f7-48be-b329-b73aaa526e5d", "siteId": "cb46c030-1825-4e81-a295-151c039dbf02", "contentMarkings": [ "footer" ] } ] }"""),
            new(typeof(SetSensitivityLabelOperation), "labelId", Guid),
            new(typeof(SetSensitivityLabelOperation), "siteId", Guid),
            new(typeof(SetSensitivityLabelOperation), "method", Names(LabelOperations.Methods, "standard when absent; privileged when a person chose the label.")),
            new(typeof(SetSensitivityLabelOperation), "contentMarkings", """{ "description": "Any of header, footer, watermark and encryption. Metadata only: nothing is drawn or encrypted." }"""),
            new(typeof(RemoveSensitivityLabelOperation), null, """{ "examples": [ { "op": "removeSensitivityLabel", "labelId": "2096f6a2-d2f7-48be-b329-b73aaa526e5d" } ] }"""),
            new(typeof(RemoveSensitivityLabelOperation), "labelId", Guid),
            new(typeof(RemoveSensitivityLabelOperation), "mode", Names(LabelOperations.Modes, "markRemoved when absent: a record of the label stays.")),
            new(typeof(SignPresentationOperation), null, """{ "examples": [ { "op": "signPresentation", "certificateRef": "team-certificate", "comments": "Approved" } ] }"""),
            new(typeof(SignPresentationOperation), "certificateRef", """{ "minLength": 1, "maxLength": 256, "description": "The name of a certificate that the host holds. Never a certificate, key or password." }"""),
            new(typeof(SignPresentationOperation), "comments", """{ "maxLength": 1024 }"""),
            new(typeof(SignPresentationOperation), "xadesLevel", Names(SignatureOperations.Levels, "baselineB when absent; baselineT adds a time stamp of the host.")),
            new(typeof(SignPresentationOperation), "algorithm", Names(SignatureOperations.Algorithms, "auto when absent: it goes by the key.")),
            new(typeof(RemoveSignaturesOperation), null, """{ "examples": [ { "op": "removeSignatures", "all": true } ] }"""),
            new(typeof(RemoveSignaturesOperation), "signatureIds", """{ "description": "IDs from verifySignatures. An OpenDocument or binary file loses all signatures when one is removed." }"""),
            new(typeof(RemoveSignaturesOperation), "all", """{ "description": "Instead of signatureIds." }"""),
            new(typeof(VerifySignaturesOperation), null, """{ "examples": [ { "op": "verifySignatures" } ] }"""),
        ];

        return SchemaConstraints.Create([.. core.Definitions], [.. core.Constraints, .. constraints]);
    }

    private static string Names(string[] names, string description)
    {
        return "{ \"enum\": [ \"" + string.Join("\", \"", names) + "\", null ], \"description\": \"" + description + "\" }";
    }
}
