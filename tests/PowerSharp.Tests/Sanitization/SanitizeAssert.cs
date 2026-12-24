// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Inspection;
using PowerSharp.Sanitization;
using PowerSharp.Testing.Conformance;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Inspection.Fixtures;

namespace PowerSharp.Tests.Sanitizing;

/// <summary>Helpers of the sanitizer tests.</summary>
internal static class SanitizeAssert
{
    // One file, because some IDs of a new deck are random.
    private static readonly Lazy<byte[]> s_seeded = new(SeededDeckBuilder.Build);

    private static readonly Lazy<string[]> s_seededErrors = new(static () => SchemaErrors(s_seeded.Value));

    /// <summary>The seeded deck as it is read from its file.</summary>
    public static Presentation Seeded()
    {
        return ObjectDecks.Load(s_seeded.Value);
    }

    public static SanitizeResult Sanitize(this Presentation deck, params SanitizeCategory[] categories)
    {
        return deck.Sanitize(new SanitizeOptions { Categories = categories });
    }

    /// <summary>How many items the inspector counts for every category.</summary>
    public static Dictionary<InspectionCategory, long> Counts(this Presentation deck)
    {
        return deck.Inspect(InspectionOptions.Default).Findings.GroupBy(static finding => finding.Category).ToDictionary(static group => group.Key, static group => group.Sum(static finding => finding.Count));
    }

    /// <summary>Saves the deck, checks the file against the schemas and reads it again.</summary>
    public static Presentation SaveAndLoad(this Presentation deck, DocumentFormat format = DocumentFormat.Pptm)
    {
        byte[] file = Bytes(deck, format);
        AssertNoNewSchemaErrors(file);
        return ObjectDecks.Load(file);
    }

    // The schemas do not declare the monikers (pc:docMk and pc:sldMk) of modern comments, which the seeded deck has before anything is removed.
    private static void AssertNoNewSchemaErrors(byte[] file)
    {
        string[] errors = [.. SchemaErrors(file).Except(s_seededErrors.Value, StringComparer.Ordinal)];
        Assert.IsEmpty(errors, string.Join('\n', errors.Take(10)));
    }

    private static string[] SchemaErrors(byte[] file)
    {
        using var stream = new MemoryStream(file, writable: false);
        return [.. new SchemaValidator(SchemaAssert.RequireSchemas()).Validate(stream).Findings.Select(static finding => finding.RuleId + " " + finding.Message)];
    }

    public static byte[] Bytes(this Presentation deck, DocumentFormat format = DocumentFormat.Pptm)
    {
        using var output = new MemoryStream();
        deck.Save(output, format);
        return output.ToArray();
    }
}
