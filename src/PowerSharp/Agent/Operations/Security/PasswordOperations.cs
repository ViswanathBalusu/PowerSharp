// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;

namespace PowerSharp.AgentInterface.Operations.Security;

/// <summary>Makes the next save encrypt the deck with a password of the host (<c>setPassword</c>, spec 32 section 12.2). The operation names the password and never has it.</summary>
public sealed record SetPasswordOperation() : DeckOperation("setPassword")
{
    /// <summary>Gets the name of the password that the host holds.</summary>
    public required string SecretRef { get; init; }

    /// <summary>Gets the scheme: <c>agile</c>, <c>standard</c> or <c>rc4CryptoApi</c>. The best one of the format of the deck when absent.</summary>
    public string? Kind { get; init; }

    /// <summary>Gets the hash of the agile encryption: <c>sha256</c>, <c>sha384</c> or <c>sha512</c>.</summary>
    public string? Hash { get; init; }

    /// <summary>Gets the key size of the agile encryption: 128, 192 or 256.</summary>
    public int? KeyBits { get; init; }

    /// <summary>Gets the iterations of the key derivation of the agile encryption.</summary>
    public int? SpinCount { get; init; }

    /// <summary>Gets whether the title, the author and the other properties are encrypted too. Only a binary PowerPoint file has the choice.</summary>
    public bool? EncryptDocumentProperties { get; init; }

    /// <summary>Gets whether a weak encryption is accepted.</summary>
    public bool? AllowWeak { get; init; }
}

/// <summary>Makes the next save write the deck without encryption (<c>removePassword</c>).</summary>
public sealed record RemovePasswordOperation() : DeckOperation("removePassword");

internal static class PasswordOperations
{
    internal const string InvalidOption = "PSA3205";
    internal const string WeakSettings = "PSA3206";

    internal const string Agile = "agile";
    internal const string Standard = "standard";
    internal const string Rc4 = "rc4CryptoApi";

    internal static readonly string[] Kinds = [Agile, Standard, Rc4];
    internal static readonly string[] Hashes = ["sha256", "sha384", "sha512"];

    private static readonly HashAlgorithmName[] s_hashes = [HashAlgorithmName.SHA256, HashAlgorithmName.SHA384, HashAlgorithmName.SHA512];
    private static readonly string[] s_keyBits = ["128", "192", "256"];

    internal static void ValidateSet(SetPasswordOperation operation, ValidationContext context)
    {
        CheckPassword(operation.SecretRef, context);
        bool isValid = CheckName(operation.Kind, Kinds, "/kind", context);
        isValid &= CheckName(operation.Hash, Hashes, "/hash", context);
        isValid &= CheckSpinCount(operation.SpinCount, EncryptionSettings.MinSpinCount, context);
        if (operation.KeyBits is { } bits and not (128 or 192 or 256))
        {
            context.Report(PsaCodes.ValueOutOfRange, "/keyBits", "The key has 128, 192 or 256 bits.", null, s_keyBits, Number(bits), "Use 256.");
            isValid = false;
        }

        if (!isValid || !CheckFormat(operation, context))
        {
            return;
        }

        string kind = operation.Kind ?? DefaultKind(context.Presentation);
        if (operation.AllowWeak != true)
        {
            if (kind != Agile)
            {
                context.Report(
                    WeakSettings,
                    operation.Kind is null ? string.Empty : "/kind",
                    kind == Rc4 ? "RC4 is a weak encryption; the binary PowerPoint formats have no other." : "The standard encryption is weak: it uses AES-128 without an integrity value, and SHA-1.",
                    null,
                    [Agile],
                    kind,
                    kind == Rc4 ? "Save the deck as .pptx and use agile, or set allowWeak to true." : "Use agile, or set allowWeak to true.");
            }

            CheckWeakSpinCount(operation.SpinCount, context);
        }
    }

    internal static void ApplySet(SetPasswordOperation operation, ApplyContext context)
    {
        SecuritySettings security = context.Presentation.Security;
        using SecretValue password = TakePassword(operation.SecretRef, context);
        security.SetPassword(password, SettingsOf(operation, context.Presentation));
        if (operation.EncryptDocumentProperties is { } encrypts)
        {
            security.EncryptDocumentProperties = encrypts;
        }

        context.ReportChanged(ElementRef.Deck);
    }

    internal static void ApplyRemove(RemovePasswordOperation operation, ApplyContext context)
    {
        if (context.Presentation.ExistingSecurity is { } security && (security.HasPassword || security.Encryption is not null || security.WasEncryptedToOpenPgp))
        {
            security.RemovePassword();
            context.ReportChanged(ElementRef.Deck);
        }
    }

    /// <summary>Reports a password that the host does not have, or that no file can have.</summary>
    internal static void CheckPassword(string reference, ValidationContext context)
    {
        using SecretValue? password = context.Host.References.ResolveSecret(context, "/secretRef", reference);
        if (password is null)
        {
            return;
        }

        try
        {
            SecretValue.ValidatePassword(password);
        }
        catch (ArgumentException)
        {
            // Not even the length is told.
            context.Report(
                SecretReferenceResolver.UnknownSecret, "/secretRef", "The secret of this name cannot be the password of a file.", null, ["a secret of 1 to 255 characters"], null, "Name another secret.");
        }
    }

    /// <summary>Gets the password that the validator found.</summary>
    /// <exception cref="InvalidOperationException">The host does not give it any more.</exception>
    internal static SecretValue TakePassword(string reference, ApplyContext context)
    {
        return context.Host.Secrets?.GetSecret(reference) ?? throw new InvalidOperationException("The host does not give the secret any more.");
    }

    internal static HashAlgorithmName? HashOf(string? name)
    {
        return name is null ? null : s_hashes[Array.IndexOf(Hashes, name)];
    }

    /// <summary>Checks a name that the schema lists, for callers that do not go through the schema.</summary>
    internal static bool CheckName(string? value, string[] names, string pointer, ValidationContext context)
    {
        if (value is null || names.Contains(value, StringComparer.Ordinal))
        {
            return true;
        }

        context.Report(PsaCodes.ValueOutOfRange, pointer, "The value is not one of the names.", null, names, MessageText.Sanitize(value), "Use one of the listed names.");
        return false;
    }

    internal static bool CheckSpinCount(int? spinCount, int min, ValidationContext context)
    {
        if (spinCount is not { } count || (count >= min && count <= EncryptionSettings.MaxSpinCount))
        {
            return true;
        }

        context.Report(
            PsaCodes.ValueOutOfRange,
            "/spinCount",
            "The spin count is out of range.",
            null,
            [Number(min) + " to " + Number(EncryptionSettings.MaxSpinCount)],
            Number(count),
            "Leave spinCount out for 100000.");
        return false;
    }

    internal static void CheckWeakSpinCount(int? spinCount, ValidationContext context)
    {
        if (spinCount < EncryptionStrength.MinSpinCount)
        {
            context.Report(
                WeakSettings,
                "/spinCount",
                "A low spin count makes it cheap to guess the password.",
                null,
                ["at least " + Number(EncryptionStrength.MinSpinCount)],
                Number(spinCount.Value),
                "Leave spinCount out, or set allowWeak to true.");
        }
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    // What an option of the operation means depends on the file that the deck came from; a new deck is a .pptx.
    private static bool CheckFormat(SetPasswordOperation operation, ValidationContext context)
    {
        bool isValid = true;
        if (IsOdf(context.Presentation))
        {
            const string Reason = "An OpenDocument file has an encryption of its own, which odpSaveOptions of the save chooses.";
            Refuse(operation.Kind is not null, "/kind", operation.Kind, Reason);
            RefuseAgile(Reason);
            RefuseProperties();
            return isValid;
        }

        if (IsBinary(context.Presentation))
        {
            const string Reason = "A binary PowerPoint file has only the RC4 CryptoAPI encryption.";
            Refuse(operation.Kind is not (null or Rc4), "/kind", operation.Kind, Reason, Rc4);
            RefuseAgile(Reason);
            return isValid;
        }

        Refuse(operation.Kind == Rc4, "/kind", operation.Kind, "Only a binary PowerPoint file has the RC4 CryptoAPI encryption.", Agile, Standard);
        if (operation.Kind == Standard)
        {
            RefuseAgile("The standard encryption has a fixed key size, hash and spin count.");
        }

        RefuseProperties();
        return isValid;

        void RefuseAgile(string reason)
        {
            Refuse(operation.Hash is not null, "/hash", operation.Hash, reason);
            Refuse(operation.KeyBits is not null, "/keyBits", operation.KeyBits?.ToString(CultureInfo.InvariantCulture), reason);
            Refuse(operation.SpinCount is not null, "/spinCount", operation.SpinCount?.ToString(CultureInfo.InvariantCulture), reason);
        }

        void RefuseProperties()
        {
            Refuse(
                operation.EncryptDocumentProperties is not null,
                "/encryptDocumentProperties",
                operation.EncryptDocumentProperties == true ? "true" : "false",
                "Only a binary PowerPoint file can leave the document properties unencrypted.");
        }

        void Refuse(bool isWrong, string pointer, string? found, string reason, params string[] expected)
        {
            if (isWrong)
            {
                context.Report(InvalidOption, pointer, reason, null, expected.Length > 0 ? expected : ["no value"], found, expected.Length > 0 ? "Use one of the expected values." : "Leave the option out.");
                isValid = false;
            }
        }
    }

    private static string DefaultKind(Presentation presentation)
    {
        return IsBinary(presentation) ? Rc4 : Agile;
    }

    // The settings are always given, so that a deck that came with a weak encryption does not keep it without a word.
    private static EncryptionSettings SettingsOf(SetPasswordOperation operation, Presentation presentation)
    {
        EncryptionKind kind = (operation.Kind ?? DefaultKind(presentation)) switch
        {
            Standard => EncryptionKind.Standard,
            Rc4 => EncryptionKind.Rc4CryptoApi,
            _ => EncryptionKind.Agile,
        };
        var defaults = new EncryptionSettings();
        return new EncryptionSettings
        {
            Kind = kind,
            Hash = HashOf(operation.Hash) ?? defaults.Hash,
            KeyBits = operation.KeyBits ?? defaults.KeyBits,
            SpinCount = operation.SpinCount ?? defaults.SpinCount,
        };
    }

    private static bool IsBinary(Presentation presentation)
    {
        return presentation.SourceFormat is DocumentFormat.Ppt or DocumentFormat.Pps or DocumentFormat.Pot or DocumentFormat.Ppt95;
    }

    private static bool IsOdf(Presentation presentation)
    {
        return presentation.SourceFormat is DocumentFormat.Odp or DocumentFormat.Otp or DocumentFormat.Fodp;
    }
}
