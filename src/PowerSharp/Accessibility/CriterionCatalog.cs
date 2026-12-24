// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.Accessibility;

/// <summary>One success criterion of WCAG 2.2 that applies to a presentation, and how it is tested (spec 40 FR-ENH-220).</summary>
/// <param name="Id">The number of the success criterion, for example <c>1.1.1</c>.</param>
/// <param name="Name">The name of the success criterion.</param>
/// <param name="Level">The conformance level: <c>A</c> or <c>AA</c>.</param>
/// <param name="Clause">The clause of EN 301 549 that sets the same requirement for documents that are no web pages, for example <c>10.1.1.1</c>.</param>
/// <param name="Rules">The lint rules that test the criterion, in ordinal order; empty for a manual criterion.</param>
/// <param name="IsManual">Whether no automatic rule tests the criterion, so that a person has to review it.</param>
/// <param name="AppliesTo">What a deck must have for the criterion to apply.</param>
internal sealed record AccessibilityCriterion(string Id, string Name, string Level, string Clause, IReadOnlyList<string> Rules, bool IsManual, AccessibilitySubject AppliesTo);

/// <summary>What a deck must have for a criterion to apply.</summary>
internal enum AccessibilitySubject
{
    /// <summary>A slide.</summary>
    Slides,

    /// <summary>Any shape.</summary>
    Content,

    /// <summary>Text, also in tables, charts and diagrams.</summary>
    Text,

    /// <summary>Content that is no text, such as a picture or a chart.</summary>
    NonText,

    /// <summary>Content that is no text, or a drawn shape or line.</summary>
    Graphics,

    /// <summary>Audio or video.</summary>
    Media,

    /// <summary>Video.</summary>
    Video,

    /// <summary>A hyperlink.</summary>
    Links,

    /// <summary>Something that is operated: a link, media, a zoom, an embedded object or a trigger.</summary>
    Interactive,

    /// <summary>A slide that advances by itself.</summary>
    AutoAdvance,

    /// <summary>Something that moves or blinks: an animation, a transition, media or an animated picture.</summary>
    Motion,
}

/// <summary>
/// The success criteria of WCAG 2.2 that apply to presentations, with the clauses of EN 301 549 and the lint rules that test them (T40.27.01, FR-ENH-220), read
/// once from the embedded <c>criteria.json</c>.
/// </summary>
/// <remarks>
/// The catalog has the criteria of levels A and AA that the author of a deck can meet or break. It leaves out the criteria of level AAA, those of live media and of
/// forms, those that EN 301 549 clause 10 does not have, and those that only the program that shows the deck can meet, such as resizing, reflow and focus.
/// </remarks>
internal static class CriterionCatalog
{
    private const string ResourceName = "PowerSharp.Accessibility.criteria.json";

    private static readonly Lazy<Loaded> s_loaded = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Gets the edition of WCAG that the criteria are taken from.</summary>
    public static string WcagVersion => s_loaded.Value.Wcag;

    /// <summary>Gets the edition of EN 301 549 that the clauses are taken from.</summary>
    public static string En301549Version => s_loaded.Value.En301549;

    /// <summary>Gets the criteria in the order of the standard.</summary>
    public static IReadOnlyList<AccessibilityCriterion> All => s_loaded.Value.Criteria;

    private static Loaded Load()
    {
        using Stream stream = typeof(CriterionCatalog).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The criterion catalog " + ResourceName + " is not embedded in the PowerSharp assembly.");
        try
        {
            return Read(stream);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("The criterion catalog " + ResourceName + " is not valid: " + ex.Message, ex);
        }
    }

    /// <summary>Reads a catalog.</summary>
    /// <param name="stream">The JSON text.</param>
    /// <returns>The catalog.</returns>
    /// <exception cref="JsonException">The text is not a catalog.</exception>
    /// <exception cref="InvalidOperationException">A criterion is given twice, or has both rules and the mark <c>manual</c>, or neither.</exception>
    internal static Loaded Read(Stream stream)
    {
        CatalogFile file = JsonSerializer.Deserialize(stream, CriterionCatalogJsonContext.Default.CatalogFile) ?? throw new JsonException("The catalog is null.");
        if (file.SchemaVersion != 1)
        {
            throw new InvalidOperationException("The criterion catalog has an unsupported schema version.");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var criteria = new List<AccessibilityCriterion>(file.Criteria.Count);
        foreach (CatalogEntry entry in file.Criteria)
        {
            string[] rules = entry.Rules is null ? [] : [.. entry.Rules];
            if (!ids.Add(entry.Id))
            {
                throw new InvalidOperationException("The criterion catalog has the criterion " + entry.Id + " twice.");
            }

            if (entry.Manual == rules.Length > 0)
            {
                throw new InvalidOperationException("The criterion " + entry.Id + " needs either rules or the mark manual.");
            }

            criteria.Add(new AccessibilityCriterion(entry.Id, entry.Name, entry.Level, entry.Clause, Array.AsReadOnly(rules), entry.Manual, entry.AppliesTo));
        }

        return new Loaded(file.Wcag, file.En301549, criteria.AsReadOnly());
    }

    internal sealed record Loaded(string Wcag, string En301549, IReadOnlyList<AccessibilityCriterion> Criteria);

    internal sealed class CatalogFile
    {
        public required int SchemaVersion { get; init; }

        public required string Wcag { get; init; }

        public required string En301549 { get; init; }

        public required List<CatalogEntry> Criteria { get; init; }
    }

    internal sealed class CatalogEntry
    {
        public required string Id { get; init; }

        public required string Name { get; init; }

        public required string Level { get; init; }

        public required string Clause { get; init; }

        public List<string>? Rules { get; init; }

        public bool Manual { get; init; }

        [JsonConverter(typeof(AccessibilitySubjectConverter))]
        public AccessibilitySubject AppliesTo { get; init; } = AccessibilitySubject.Slides;
    }
}

internal sealed class AccessibilitySubjectConverter() : JsonStringEnumConverter<AccessibilitySubject>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(CriterionCatalog.CatalogFile))]
internal sealed partial class CriterionCatalogJsonContext : JsonSerializerContext;
