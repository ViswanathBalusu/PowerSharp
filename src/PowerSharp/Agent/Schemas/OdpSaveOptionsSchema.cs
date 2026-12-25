// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The JSON of <see cref="OdpSaveOptions"/> for agents (<c>odpSaveOptions</c>, spec 23 section 12.2, FR-ODP-502), which previewConversion and the save tool take. Its schema
/// is published as <c>odp-save-options</c>.
/// </summary>
/// <remarks>
/// A member that is left out keeps the default of <see cref="OdpSaveOptions"/>. <see cref="OdpSaveOptions.ReportCollector"/> is a matter of the host and has no member. A
/// password is never part of the options: the security operations set it.
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OdpSaveOptionsJson
{
    internal const string InvalidValue = "PSA2301";
    internal const string LossRejected = "PSA2302";

    internal static readonly string[] VersionNames = ["odf12", "odf13", "odf14"];
    internal static readonly string[] ExtensionNames = ["libreOffice", "powerSharpRoundTrip"];
    internal static readonly string[] TableStyleNames = ["templateAndDirect", "directOnly"];
    internal static readonly string[] CipherNames = ["aes256Cbc", "aes256Gcm"];
    internal static readonly string[] PolicyNames = ["approximateAndReport", "dropAndReport", "fail"];

    /// <summary>Gets <see cref="OdpSaveOptions.Version"/>: <c>odf12</c>, <c>odf13</c> or <c>odf14</c>.</summary>
    public string? Version { get; init; }

    /// <summary>Gets <see cref="OdpSaveOptions.Extensions"/>: <c>libreOffice</c> and <c>powerSharpRoundTrip</c>. An empty list writes none.</summary>
    public IReadOnlyList<string>? Extensions { get; init; }

    /// <summary>Gets <see cref="OdpSaveOptions.Flat"/>, which has to agree with the format: only <c>fodp</c> is flat.</summary>
    public bool? Flat { get; init; }

    /// <summary>Gets <see cref="OdpSaveOptions.Template"/>, which has to agree with the format: only <c>otp</c> is a template.</summary>
    public bool? Template { get; init; }

    /// <summary>Gets <see cref="OdpSaveOptions.TableStyles"/>: <c>templateAndDirect</c> or <c>directOnly</c>.</summary>
    public string? TableStyles { get; init; }

    /// <summary>Gets <see cref="OdpSaveOptions.WriteThumbnail"/>.</summary>
    public bool? WriteThumbnail { get; init; }

    /// <summary>Gets <see cref="OdpSaveOptions.WriteObjectReplacements"/>.</summary>
    public bool? WriteObjectReplacements { get; init; }

    /// <summary>Gets <see cref="OdpSaveOptions.WriteSvgRasterFallback"/>.</summary>
    public bool? WriteSvgRasterFallback { get; init; }

    /// <summary>Gets <see cref="OdpSaveOptions.EmbedFonts"/>.</summary>
    public bool? EmbedFonts { get; init; }

    /// <summary>Gets <see cref="OdpSaveOptions.Encryption"/>, which counts only for a deck with a password.</summary>
    public OdfEncryptionOptionsJson? Encryption { get; init; }

    /// <summary>Gets <see cref="OdpSaveOptions.LossPolicy"/>: <c>approximateAndReport</c>, <c>dropAndReport</c> or <c>fail</c>.</summary>
    public string? LossPolicy { get; init; }

    /// <summary>Reads the options from JSON: the text is checked against the published schema first.</summary>
    /// <param name="json">The JSON object.</param>
    /// <param name="options">The options, or <see langword="null"/> when there are errors.</param>
    /// <param name="errors">What is wrong with the text; empty when it was read. <see cref="Validate"/> is not part of it.</param>
    /// <returns><see langword="true"/> when the options were read.</returns>
    internal static bool TryRead(JsonElement json, [NotNullWhen(true)] out OdpSaveOptionsJson? options, out IReadOnlyList<OpError> errors)
    {
        JsonSchemaValidationResult result = OdpSaveOptionsSchema.Schema.Validate(json);
        if (!result.IsValid)
        {
            options = null;
            errors = [.. result.Violations.Select(static found => new OpError(found.Code, null, null, found.InstancePointer, found.Message, null, found.Expected, found.Found, found.Hint))];
            return false;
        }

        options = json.Deserialize(OdpSaveOptionsJsonContext.Default.OdpSaveOptionsJson)!;
        errors = [];
        return true;
    }

    /// <summary>Checks the values, and the options that have to agree with the format.</summary>
    /// <param name="format">The format of the save: <see cref="DocumentFormat.Odp"/>, <see cref="DocumentFormat.Otp"/> or <see cref="DocumentFormat.Fodp"/>.</param>
    /// <returns>The errors, all of them <c>PSA2301</c>, with JSON Pointers from these options on; none when a save can use them.</returns>
    /// <exception cref="ArgumentException"><paramref name="format"/> is not an OpenDocument format.</exception>
    public IReadOnlyList<OpError> Validate(DocumentFormat format)
    {
        if (format is not (DocumentFormat.Odp or DocumentFormat.Otp or DocumentFormat.Fodp))
        {
            throw new ArgumentException("The format is not Odp, Otp or Fodp.", nameof(format));
        }

        var errors = new List<OpError>();
        Name("/version", Version, VersionNames, "an OpenDocument version");
        for (int i = 0; i < (Extensions?.Count ?? 0); i++)
        {
            Name("/extensions/" + MessageText.Invariant(i), Extensions![i] ?? "null", ExtensionNames, "an extension");
        }

        Name("/tableStyles", TableStyles, TableStyleNames, "a way to write table styles");
        Name("/lossPolicy", LossPolicy, PolicyNames, "a loss policy");
        Agrees("flat", Flat, format == DocumentFormat.Fodp, "fodp");
        Agrees("template", Template, format == DocumentFormat.Otp, "otp");
        if (Encryption is { } encryption)
        {
            Name("/encryption/cipher", encryption.Cipher, CipherNames, "a cipher");
            if (encryption.Cipher == CipherNames[1] && Version != VersionNames[2])
            {
                Add("/encryption/cipher", "The cipher aes256Gcm needs the version odf14.", [CipherNames[0]], encryption.Cipher, "Use aes256Cbc, or set version to odf14.");
            }

            if (encryption.Pbkdf2Iterations is < OdfEncryptionOptions.MinPbkdf2Iterations or > OdfEncryptionOptions.MaxPbkdf2Iterations)
            {
                string range = MessageText.Invariant(OdfEncryptionOptions.MinPbkdf2Iterations) + " to " + MessageText.Invariant(OdfEncryptionOptions.MaxPbkdf2Iterations);
                Add("/encryption/pbkdf2Iterations", "The number of iterations is not from " + range + ".", [range], MessageText.Invariant(encryption.Pbkdf2Iterations.Value), "Leave the option out for the default.");
            }

            Recipients(encryption.OpenPgpRecipients ?? []);
        }

        return errors;

        void Recipients(IReadOnlyList<string> keys)
        {
            const string Pointer = "/encryption/openPgpRecipients";
            if (keys.Count > OdfPgpKeyInfo.MaxKeys)
            {
                string most = MessageText.Invariant(OdfPgpKeyInfo.MaxKeys);
                Add(Pointer, "There are more than " + most + " recipients.", ["at most " + most], MessageText.Invariant(keys.Count), "Name fewer recipients.");
                return;
            }

            if (keys.Count > 0 && (format == DocumentFormat.Fodp || Version == VersionNames[0]))
            {
                Add(Pointer, "OpenPGP recipients need the format odp or otp and the version odf13 or odf14.", VersionNames[1..], format == DocumentFormat.Fodp ? "fodp" : VersionNames[0], "Change the format or the version, or leave the recipients out.");
            }

            for (int i = 0; i < keys.Count; i++)
            {
                if (OdfEncryptionOptionsJson.ToRecipient(keys[i]) is null)
                {
                    Add(Pointer + "/" + MessageText.Invariant(i), "The recipient is not an OpenPGP public key in Base64 that can encrypt with RSA, or with ECDH and a NIST or Brainpool curve.",
                        ["the Base64 of an exported binary public key"], MessageText.Invariant(keys[i]?.Length ?? 0) + " characters", "Export the public key in binary form, without armor, and write it in Base64.");
                }
            }
        }

        void Name(string pointer, string? value, string[] names, string what)
        {
            if (value is not null && !names.Contains(value, StringComparer.Ordinal))
            {
                string found = MessageText.Sanitize(value);
                Add(pointer, "'" + found + "' is not " + what + ".", names, found, "Use one of the listed values.");
            }
        }

        void Agrees(string member, bool? value, bool expected, string only)
        {
            if (value is { } given && given != expected)
            {
                Add("/" + member, "The option " + member + " does not agree with the format: it is true for " + only + " and false for the others.", [expected ? "true" : "false"], given ? "true" : "false", "Leave the option out; the format decides.");
            }
        }

        void Add(string pointer, string message, IReadOnlyList<string> expected, string found, string hint)
        {
            errors.Add(new OpError(InvalidValue, null, null, pointer, message, null, expected, found, hint));
        }
    }

    /// <summary>Gives the options for a save, with the defaults for what these leave out. <see cref="Validate"/> has to find no errors first.</summary>
    /// <returns>The options.</returns>
    public OdpSaveOptions ToOptions()
    {
        var defaults = new OdpSaveOptions();
        return defaults with
        {
            Version = Value(Version, VersionNames, defaults.Version),
            Extensions = Extensions is null
                ? defaults.Extensions
                : (Extensions.Contains(ExtensionNames[0]) ? OdfExtensions.LibreOffice : OdfExtensions.None) | (Extensions.Contains(ExtensionNames[1]) ? OdfExtensions.PowerSharpRoundTrip : OdfExtensions.None),
            Flat = Flat ?? defaults.Flat,
            Template = Template ?? defaults.Template,
            TableStyles = Value(TableStyles, TableStyleNames, defaults.TableStyles),
            WriteThumbnail = WriteThumbnail ?? defaults.WriteThumbnail,
            WriteObjectReplacements = WriteObjectReplacements ?? defaults.WriteObjectReplacements,
            WriteSvgRasterFallback = WriteSvgRasterFallback ?? defaults.WriteSvgRasterFallback,
            EmbedFonts = EmbedFonts ?? defaults.EmbedFonts,
            Encryption = Encryption is null
                ? defaults.Encryption
                : defaults.Encryption with
                {
                    Cipher = Value(Encryption.Cipher, CipherNames, defaults.Encryption.Cipher),
                    Pbkdf2Iterations = Encryption.Pbkdf2Iterations ?? defaults.Encryption.Pbkdf2Iterations,
                    EncryptThumbnail = Encryption.EncryptThumbnail ?? defaults.Encryption.EncryptThumbnail,
                    OpenPgpRecipients = Encryption.OpenPgpRecipients is null
                        ? defaults.Encryption.OpenPgpRecipients
                        : [.. Encryption.OpenPgpRecipients.Select(static key => OdfEncryptionOptionsJson.ToRecipient(key) ?? throw new InvalidOperationException("The options were not validated."))],
                },
            LossPolicy = Value(LossPolicy, PolicyNames, defaults.LossPolicy),
        };
    }

    // The names are those of the members of the enumeration in camel case.
    private static T Value<T>(string? name, string[] names, T initial)
        where T : struct, Enum
    {
        return name is null ? initial : Enum.Parse<T>(Array.Find(names, known => known == name) ?? throw new InvalidOperationException("The options were not validated."), ignoreCase: true);
    }
}

/// <summary>The JSON of <see cref="OdfEncryptionOptions"/>. A member that is left out keeps the default.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OdfEncryptionOptionsJson
{
    /// <summary>Gets <see cref="OdfEncryptionOptions.Cipher"/>: <c>aes256Cbc</c> or <c>aes256Gcm</c>, which needs <c>odf14</c>.</summary>
    public string? Cipher { get; init; }

    /// <summary>Gets <see cref="OdfEncryptionOptions.Pbkdf2Iterations"/>, from 10,000 to 10,000,000.</summary>
    public int? Pbkdf2Iterations { get; init; }

    /// <summary>Gets <see cref="OdfEncryptionOptions.EncryptThumbnail"/>.</summary>
    public bool? EncryptThumbnail { get; init; }

    /// <summary>Gets <see cref="OdfEncryptionOptions.OpenPgpRecipients"/>: the binary OpenPGP public key of each recipient in Base64. A public key is no secret.</summary>
    public IReadOnlyList<string>? OpenPgpRecipients { get; init; }

    /// <summary>Reads a recipient.</summary>
    /// <param name="key">The Base64 text.</param>
    /// <returns>The recipient, or <see langword="null"/> when the text is no key that encrypts.</returns>
    internal static OpenPgpRecipient? ToRecipient(string? key)
    {
        try
        {
            return key is null ? null : OpenPgpRecipient.FromPublicKey(Convert.FromBase64String(key));
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>The published schema of <see cref="OdpSaveOptionsJson"/> and what its generation adds to the shape of the type.</summary>
internal static class OdpSaveOptionsSchema
{
    /// <summary>The name of the schema document.</summary>
    internal const string SchemaName = "odp-save-options";

    private static readonly Lazy<JsonSchemaValidator> s_schema = new(static () =>
    {
        _ = AgentSchemas.TryGetText(SchemaName, out string? text);
        using var document = JsonDocument.Parse(text!);
        return JsonSchemaValidator.Create(document.RootElement);
    });

    /// <summary>Gets the validator of the embedded schema.</summary>
    internal static JsonSchemaValidator Schema => s_schema.Value;

    /// <summary>Adds the constraints of the options.</summary>
    /// <param name="constraints">The constraints to add to.</param>
    /// <returns>Both together.</returns>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        return constraints.Combine(SchemaConstraints.Create(
            null,
            [
                Describe("version", Names(OdpSaveOptionsJson.VersionNames) + "; odf13 by default."),
                Describe("extensions", "Any of " + Names(OdpSaveOptionsJson.ExtensionNames) + "; both by default, none for an empty list."),
                Describe("flat", "True only for the format fodp, which decides it."),
                Describe("template", "True only for the format otp, which decides it."),
                Describe("tableStyles", Names(OdpSaveOptionsJson.TableStyleNames) + "; templateAndDirect by default."),
                Describe("writeThumbnail", "Write a picture of the first slide; true by default."),
                Describe("writeObjectReplacements", "Write a PNG beside every chart and embedded object; true by default."),
                Describe("writeSvgRasterFallback", "Write a PNG beside every SVG image; true by default."),
                Describe("embedFonts", "Embed the fonts that allow it; false by default."),
                Describe("encryption", "How a deck with a password, or with OpenPGP recipients, is encrypted. The password is not an option."),
                Describe("lossPolicy", Names(OdpSaveOptionsJson.PolicyNames) + "; approximateAndReport by default. With fail a save that would lose content writes nothing."),
                new(typeof(OdfEncryptionOptionsJson), "cipher", """{ "description": "aes256Cbc (default), or aes256Gcm with the version odf14." }"""),
                new(typeof(OdfEncryptionOptionsJson), "pbkdf2Iterations", """{ "description": "10000 to 10000000; 100000 by default." }"""),
                new(typeof(OdfEncryptionOptionsJson), "encryptThumbnail", """{ "description": "Keep the thumbnail, encrypted; by default an encrypted file has none." }"""),
                new(typeof(OdfEncryptionOptionsJson), "openPgpRecipients", """{ "description": "Encrypt to these people instead of with a password: the binary OpenPGP public key of each in Base64. Needs odf13 or odf14, and not fodp." }"""),
            ]));
    }

    private static string Names(string[] names)
    {
        return names.Length == 2 ? names[0] + " or " + names[1] : string.Create(CultureInfo.InvariantCulture, $"{string.Join(", ", names[..^1])} or {names[^1]}");
    }

    private static SchemaConstraint Describe(string property, string description)
    {
        return new SchemaConstraint(typeof(OdpSaveOptionsJson), property, "{ \"description\": \"" + description + "\" }");
    }
}

/// <summary>The source-generated metadata of <see cref="OdpSaveOptionsJson"/>.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(OdpSaveOptionsJson))]
internal sealed partial class OdpSaveOptionsJsonContext : JsonSerializerContext;
