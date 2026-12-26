// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Security;
using PowerSharp.Security.Protection;

namespace PowerSharp.AgentInterface.Operations.Security;

/// <summary>
/// Makes the next save write a "password to modify" (<c>setWriteProtection</c>, spec 32 section 12.2). It is a notice for the programs that open the file: the content is not encrypted.
/// </summary>
public sealed record SetWriteProtectionOperation() : DeckOperation("setWriteProtection")
{
    /// <summary>Gets the name of the password that the host holds.</summary>
    public required string SecretRef { get; init; }

    /// <summary>Gets the hash: <c>sha256</c>, <c>sha384</c> or <c>sha512</c>, which is the default.</summary>
    public string? Hash { get; init; }

    /// <summary>Gets the iterations of the hash.</summary>
    public int? SpinCount { get; init; }

    /// <summary>Gets whether a low spin count is accepted.</summary>
    public bool? AllowWeak { get; init; }
}

/// <summary>Removes the "password to modify" (<c>removeWriteProtection</c>).</summary>
public sealed record RemoveWriteProtectionOperation() : DeckOperation("removeWriteProtection");

/// <summary>Sets whether programs offer to open the deck read-only (<c>setReadOnlyRecommended</c>).</summary>
public sealed record SetReadOnlyRecommendedOperation() : DeckOperation("setReadOnlyRecommended")
{
    /// <summary>Gets whether they do.</summary>
    public required bool Value { get; init; }
}

/// <summary>Marks the deck as final or takes the mark away (<c>setMarkedAsFinal</c>). It is a notice, no protection.</summary>
public sealed record SetMarkedAsFinalOperation() : DeckOperation("setMarkedAsFinal")
{
    /// <summary>Gets whether the deck is final.</summary>
    public required bool Value { get; init; }
}

internal static class ProtectionOperations
{
    internal static void ValidateSet(SetWriteProtectionOperation operation, ValidationContext context)
    {
        PasswordOperations.CheckPassword(operation.SecretRef, context);
        _ = PasswordOperations.CheckName(operation.Hash, PasswordOperations.Hashes, "/hash", context);
        if (PasswordOperations.CheckSpinCount(operation.SpinCount, EncryptionSettings.MinSpinCount, context) && operation.AllowWeak != true)
        {
            PasswordOperations.CheckWeakSpinCount(operation.SpinCount, context);
        }
    }

    internal static void ApplySet(SetWriteProtectionOperation operation, ApplyContext context)
    {
        var defaults = new WriteProtectionSettings();
        using SecretValue password = PasswordOperations.TakePassword(operation.SecretRef, context);
        context.Presentation.Security.SetWriteProtection(
            password, new WriteProtectionSettings { Hash = PasswordOperations.HashOf(operation.Hash) ?? defaults.Hash, SpinCount = operation.SpinCount ?? defaults.SpinCount });
        context.ReportChanged(ElementRef.Deck);
    }

    internal static void ApplyRemove(RemoveWriteProtectionOperation operation, ApplyContext context)
    {
        if (context.Presentation.ExistingSecurity is { WriteProtection: not null } security)
        {
            security.RemoveWriteProtection();
            context.ReportChanged(ElementRef.Deck);
        }
    }

    internal static void ApplyReadOnly(SetReadOnlyRecommendedOperation operation, ApplyContext context)
    {
        if (DocSecurityMapper.SetReadOnlyRecommended(context.Presentation.Properties, operation.Value))
        {
            context.ReportChanged(ElementRef.Deck);
        }
    }

    internal static void ApplyFinal(SetMarkedAsFinalOperation operation, ApplyContext context)
    {
        DocumentProperties properties = context.Presentation.Properties;
        bool changes = operation.Value ? !DocSecurityMapper.GetMarkedAsFinal(properties) : DocSecurityMapper.ClearMarkedAsFinal(properties, null);
        if (operation.Value)
        {
            _ = DocSecurityMapper.SetMarkedAsFinal(properties);
        }

        if (changes)
        {
            context.ReportChanged(ElementRef.Deck);
        }
    }

    internal static void Accept(DeckOperation operation, ValidationContext context)
    {
        // Such an operation is right for every deck.
    }
}
