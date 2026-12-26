// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Options;

/// <summary>
/// The JSON of the <c>package</c> object in the save options of an agent (spec 06 section 12.2, FR-PKG-501). Its schema is published as <c>package-options</c>; the type gives it its
/// shape, and <see cref="PackageOptionsParser"/> reads it.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record PackageOptionsJson
{
    /// <summary>Gets when Zip64 records are written: one of <see cref="PackageOptionsParser.Zip64Names"/>.</summary>
    public string? Zip64 { get; init; }

    /// <summary>Gets the compression level, 0 to 9.</summary>
    public int? CompressionLevel { get; init; }

    /// <summary>Gets the conformance class: one of <see cref="PackageOptionsParser.ConformanceNames"/>.</summary>
    public string? Conformance { get; init; }

    /// <summary>Gets whether a save as Strict may drop what Strict cannot hold.</summary>
    public bool? AllowContentLoss { get; init; }
}

/// <summary>What the options have to be compared with: the size of the package and what Strict cannot hold.</summary>
/// <param name="Entries">The number of ZIP entries that the save writes at least.</param>
/// <param name="LargestPart">The bytes of the largest part.</param>
/// <param name="StoredBytes">The bytes of the parts that are stored without compression, such as pictures and media.</param>
/// <param name="FindStrictContent">Finds the parts and constructs that Strict cannot hold. It is called only for options that ask for Strict.</param>
internal sealed record PackageDeckFacts(long Entries, long LargestPart, long StoredBytes, Func<IReadOnlyList<(string PartName, string Construct)>> FindStrictContent)
{
    /// <summary>Gets whether a ZIP file of the deck cannot do without Zip64 records.</summary>
    internal bool NeedsZip64 => Entries > ushort.MaxValue - 1 || LargestPart > uint.MaxValue - 1L || StoredBytes > uint.MaxValue - 1L;

    /// <summary>Looks at a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="cancellationToken">Cancels the look for what Strict cannot hold.</param>
    /// <returns>The facts.</returns>
    internal static PackageDeckFacts Of(Presentation presentation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        long entries = 0;
        long largest = 0;
        long stored = 0;
        foreach (OpcPart part in presentation.SourcePackage?.Package.Parts ?? [])
        {
            long length = part.Length ?? 0;
            entries++;
            largest = Math.Max(largest, length);
            stored += part.ContentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase) || part.ContentType is "image/png" or "image/jpeg" ? length : 0;
        }

        return new PackageDeckFacts(entries, largest, stored, () => PptxPresentationSaver.FindStrictContent(presentation, new SaveOptions(), cancellationToken));
    }
}

/// <summary>Reads the <c>package</c> object in the save options of an agent and maps it to <see cref="PackageWriteOptions"/> (FR-PKG-501).</summary>
/// <remarks>
/// It reads the object member by member instead of by the published schema, so that a wrong name or value is reported with the code of the chapter and with the name that was probably meant:
/// <c>PSA0601</c> to <c>PSA0604</c>. A member that is left out keeps the default of <see cref="PackageWriteOptions"/>.
/// </remarks>
internal static class PackageOptionsParser
{
    internal const string LevelOutOfRange = "PSA0601";
    internal const string Zip64Required = "PSA0602";
    internal const string StrictWouldDrop = "PSA0603";
    internal const string UnknownOption = "PSA0604";

    /// <summary>The name of the schema document.</summary>
    internal const string SchemaName = "package-options";

    private const string Zip64 = "zip64";
    private const string Level = "compressionLevel";
    private const string Conformance = "conformance";
    private const string AllowContentLoss = "allowContentLoss";
    private const int MaxKinds = 10;

    // Stands for a value that has no text to show.
    private const string NotText = "(not valid Unicode text)";

    internal static readonly string[] Zip64Names = ["ifNecessary", "always", "never"];
    internal static readonly string[] ConformanceNames = ["transitional", "strict"];

    private static readonly Zip64Mode[] s_zip64 = [Zip64Mode.IfNecessary, Zip64Mode.Always, Zip64Mode.Never];
    private static readonly string[] s_members = [Zip64, Level, Conformance, AllowContentLoss];

    /// <summary>Reads the options.</summary>
    /// <param name="json">The object.</param>
    /// <param name="deck">What the deck needs, or <see langword="null"/> to check the options alone.</param>
    /// <param name="errors">What is wrong, with JSON Pointers from the object on; empty when the options can be used.</param>
    /// <returns>The options, or <see langword="null"/> when there are errors.</returns>
    internal static PackageWriteOptions? Parse(JsonElement json, PackageDeckFacts? deck, out IReadOnlyList<OpError> errors)
    {
        var found = new List<OpError>();
        var options = new PackageWriteOptions();
        errors = found;
        if (json.ValueKind != JsonValueKind.Object)
        {
            found.Add(Error(UnknownOption, string.Empty, "The package options are not an object.", s_members, Shown(json), "Give an object with any of " + string.Join(", ", s_members) + "."));
            return null;
        }

        bool allowsLoss = false;
        foreach (JsonProperty member in json.EnumerateObject())
        {
            if (Text(() => member.Name) is not { } memberName)
            {
                found.Add(Error(UnknownOption, string.Empty, "The name of a member is not valid Unicode text.", s_members, NotText, "Use one of the listed names."));
                continue;
            }

            switch (memberName)
            {
                case Zip64:
                    options = Name(member, Zip64Names, found) is int mode and >= 0 ? options with { Zip64 = s_zip64[mode] } : options;
                    break;
                case Conformance:
                    options = Name(member, ConformanceNames, found) == 1 ? options with { Conformance = ConformanceClass.Strict } : options;
                    break;
                case Level when member.Value.ValueKind == JsonValueKind.Number:
                    if (member.Value.TryGetInt32(out int level) && level is >= ZipWriteOptions.MinCompressionLevel and <= ZipWriteOptions.MaxCompressionLevel)
                    {
                        options = options with { CompressionLevel = level };
                    }
                    else
                    {
                        found.Add(Error(LevelOutOfRange, "/" + Level, null, ["0 to 9"], Shown(member.Value), "6 is the default; 0 stores without compression."));
                    }

                    break;
                case Level:
                    found.Add(Error(UnknownOption, "/" + Level, "The compression level is not a number.", ["0 to 9"], Shown(member.Value), "6 is the default; 0 stores without compression."));
                    break;
                case AllowContentLoss when member.Value.ValueKind is JsonValueKind.True or JsonValueKind.False:
                    allowsLoss = member.Value.GetBoolean();
                    break;
                case AllowContentLoss:
                    found.Add(Error(UnknownOption, "/" + AllowContentLoss, "The value of allowContentLoss is not a Boolean.", ["true", "false"], Shown(member.Value), "Use true or false."));
                    break;
                default:
                    string name = MessageText.Sanitize(memberName);
                    found.Add(Error(UnknownOption, "/" + name.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal), "'" + name + "' is not a package option.", s_members, name, Nearest(memberName, s_members)));
                    break;
            }
        }

        if (deck is not null)
        {
            CheckDeck(options, allowsLoss, deck, found);
        }

        return found.Count == 0 ? options : null;
    }

    /// <summary>Gives the options of a save that write such a package.</summary>
    /// <param name="package">The options that <see cref="Parse"/> returned.</param>
    /// <param name="options">The options to start from.</param>
    /// <returns>The options with the class, the Zip64 mode and the compression of the package. A save has four levels: 0 is none, 1 to 3 the fastest, 4 to 8 the default and 9 the smallest.</returns>
    internal static PptxSaveOptions Apply(PackageWriteOptions package, PptxSaveOptions options)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(options);
        return options with
        {
            Conformance = package.Conformance == ConformanceClass.Strict ? OoxmlConformance.Strict : OoxmlConformance.Transitional,
            Zip64 = package.Zip64,
            Compression = package.CompressionLevel switch
            {
                0 => CompressionLevel.NoCompression,
                <= 3 => CompressionLevel.Fastest,
                <= 8 => CompressionLevel.Optimal,
                _ => CompressionLevel.SmallestSize,
            },
        };
    }

    /// <summary>Adds the descriptions of the published schema.</summary>
    /// <param name="constraints">The constraints to add to.</param>
    /// <returns>Both together.</returns>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        ArgumentNullException.ThrowIfNull(constraints);
        return constraints.Combine(SchemaConstraints.Create(
            null,
            [
                new(typeof(PackageOptionsJson), Zip64, """{ "enum": [ "ifNecessary", "always", "never", null ], "description": "When Zip64 records are written; ifNecessary by default. With never a deck that needs them is refused." }"""),
                new(typeof(PackageOptionsJson), Level, """{ "minimum": 0, "maximum": 9, "description": "0 stores without compression, 9 is the smallest; 6 by default." }"""),
                new(typeof(PackageOptionsJson), Conformance, """{ "enum": [ "transitional", "strict", null ], "description": "The class of ISO/IEC 29500; transitional by default." }"""),
                new(typeof(PackageOptionsJson), AllowContentLoss, """{ "description": "Lets a save as strict drop what only transitional can hold; false by default, which refuses it." }"""),
            ]));
    }

    private static void CheckDeck(PackageWriteOptions options, bool allowsLoss, PackageDeckFacts deck, List<OpError> errors)
    {
        if (options.Zip64 == Zip64Mode.Never && deck.NeedsZip64)
        {
            errors.Add(Error(Zip64Required, "/" + Zip64, null, ["ifNecessary", "always"], "never", "Use ifNecessary."));
        }

        if (options.Conformance == ConformanceClass.Strict && !allowsLoss && deck.FindStrictContent() is { Count: > 0 } lost)
        {
            // The constructs come from the names in the file: untrusted text.
            string[] kinds = [.. lost.Select(static item => MessageText.Sanitize(item.Construct)).Distinct(StringComparer.Ordinal)];
            string more = kinds.Length > MaxKinds ? " and " + MessageText.Invariant(kinds.Length - MaxKinds) + " more" : string.Empty;
            errors.Add(Error(
                StrictWouldDrop, "/" + Conformance, null, ["allowContentLoss: true"], "strict", "Set allowContentLoss to true, or use transitional. Strict would drop: " + string.Join(", ", kinds.Take(MaxKinds)) + more + "."));
        }
    }

    // The index of the name, or -1 after an error was reported.
    private static int Name(JsonProperty member, string[] names, List<OpError> errors)
    {
        string? value = member.Value.ValueKind == JsonValueKind.String ? Text(member.Value.GetString) : null;
        int index = Array.IndexOf(names, value);
        if (index < 0)
        {
            string shown = Shown(member.Value);
            errors.Add(Error(UnknownOption, "/" + member.Name, "'" + shown + "' is not a value of " + member.Name + ".", names, shown, value is null ? "Use one of the listed values." : Nearest(value, names)));
        }

        return index;
    }

    private static string Nearest(string requested, string[] names)
    {
        var suggestions = new NameSuggestions();
        foreach (string name in names)
        {
            suggestions.Offer(name, requested);
        }

        return "Did you mean " + suggestions.ToArray()[0] + "?";
    }

    private static string Shown(JsonElement value)
    {
        return Text(() => value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText()) is { } text ? MessageText.Sanitize(text) : NotText;
    }

    // The JSON reader checks the text of a string only when it is asked for: bytes that are not UTF-8 and half a surrogate pair fail then.
    private static string? Text(Func<string?> read)
    {
        try
        {
            return read();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static OpError Error(string code, string pointer, string? detail, IReadOnlyList<string> expected, string found, string hint)
    {
        return new OpError(code, null, null, pointer, PsaCodes.Format(code, detail), null, expected, found, hint);
    }
}

/// <summary>The source-generated metadata of <see cref="PackageOptionsJson"/>.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PackageOptionsJson))]
internal sealed partial class PackageOptionsJsonContext : JsonSerializerContext;
