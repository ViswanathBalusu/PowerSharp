// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using PowerSharp.Testing.Harness;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>A difference that a chain of formats may make (FR-TST-096), and the reason it may.</summary>
/// <param name="Id">The rule ID, <c>NR-&lt;chapter&gt;-&lt;nn&gt;</c>, with the chapter of the format in the middle.</param>
/// <param name="Description">What is lost or changed.</param>
/// <param name="Justification">Why it may be, with the requirement, and what stays reported.</param>
public sealed record CrossFormatRule(string Id, string Description, string Justification)
{
    /// <summary>Gets the losses of which the chain must have reported one: a code, or a code with a feature key as <c>PS2241:effect.glow</c>. Empty for a difference that is no loss.</summary>
    public IReadOnlyList<string> Losses { get => field ?? []; init; }

    /// <summary>Gets the elements in which the difference is, or which are lost or added, with the prefixes of the normalization tables. Empty for any place.</summary>
    public IReadOnlyList<string> Elements { get => field ?? []; init; }

    /// <summary>Gets the names of the attributes that differ. Empty for any difference.</summary>
    public IReadOnlyList<string> Attributes { get => field ?? []; init; }

    /// <summary>Gets the ends of the content types of the parts, such as <c>presentationml.tags+xml</c>. Empty for any part.</summary>
    public IReadOnlyList<string> Parts { get => field ?? []; init; }

    /// <summary>Gets the ends of the types of the relationships that differ, such as <c>/tags</c>. Empty for any difference.</summary>
    public IReadOnlyList<string> Relationships { get => field ?? []; init; }

    /// <summary>Gets the kinds of the difference, as <see cref="RoundTripFinding.Kind"/> has them. Empty for any kind.</summary>
    public IReadOnlyList<string> Kinds { get => field ?? []; init; }

    /// <summary>Tells whether a reported loss is one that the rule names.</summary>
    /// <param name="loss">The loss: the code, or the code, a colon and the feature key.</param>
    /// <returns><see langword="true"/> when the rule names it with the feature or names its code alone.</returns>
    public bool Explains(string loss)
    {
        ArgumentNullException.ThrowIfNull(loss);
        return Losses.Any(name => loss.Equals(name, StringComparison.Ordinal) || loss.StartsWith(name + ":", StringComparison.Ordinal));
    }

    internal bool Accepts(RoundTripFinding finding, string? contentType, IEnumerable<string> losses)
    {
        return (Kinds.Count == 0 || Kinds.Contains(finding.Kind, StringComparer.Ordinal))
            && (Parts.Count == 0 || (contentType is not null && Parts.Any(end => contentType.EndsWith(end, StringComparison.Ordinal))))
            && (Relationships.Count == 0 || Relationships.Any(end => Names(finding.Expected ?? finding.Actual, end)))
            && AcceptsPath(finding.Path)
            && (Losses.Count == 0 || losses.Any(Explains));
    }

    // The path is /p:sld/p:cSld/p:spTree/p:sp[2]/p:spPr/a:ln@w: a rule for an element covers what is in it too.
    private bool AcceptsPath(string? path)
    {
        if (Elements.Count == 0 && Attributes.Count == 0)
        {
            return true;
        }

        if (path is null)
        {
            return false;
        }

        int at = path.IndexOf('@', StringComparison.Ordinal);
        string? attribute = at < 0 ? null : path[(at + 1)..];
        IEnumerable<string> steps = (at < 0 ? path : path[..at]).Split('/', StringSplitOptions.RemoveEmptyEntries).Select(static step => step.Split('[')[0]);
        return (Elements.Count == 0 || steps.Any(step => Elements.Contains(step, StringComparer.Ordinal)))
            && (Attributes.Count == 0 || (attribute is not null && Attributes.Contains(attribute, StringComparer.Ordinal)));
    }

    // A relationship is written as "rId7 = type mode target".
    private static bool Names(string? relationship, string end)
    {
        return relationship is not null && relationship.Split(' ').Any(word => word.EndsWith(end, StringComparison.Ordinal));
    }
}

/// <summary>A profile that cannot be used: a file that is not valid JSON of the format, or a rule without what a rule needs.</summary>
public sealed class CrossFormatProfileException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>
/// The rules of one chain of formats (T36.25.01, FR-TST-096), from <c>tests/PowerSharp.Conformance/Normalizations/pptx-ppt.json</c> (chapter 22) or <c>pptx-odp.json</c> (chapter
/// 23). They are apart from <see cref="NormalizationProfile.Default"/>, because a PPTX round trip must not make these differences.
/// </summary>
public sealed partial class CrossFormatProfile
{
    private const string ResourcePrefix = "CrossFormat/";

    private CrossFormatProfile(IReadOnlyList<string> chain, IReadOnlyList<CrossFormatRule> rules)
    {
        Chain = chain;
        Rules = rules;
    }

    /// <summary>Gets the formats of the chain, for example <c>pptx</c>, <c>ppt</c>, <c>pptx</c>.</summary>
    public IReadOnlyList<string> Chain { get; }

    /// <summary>Gets the rules in the order of their IDs.</summary>
    public IReadOnlyList<CrossFormatRule> Rules { get; }

    /// <summary>Reads a profile of the repository.</summary>
    /// <param name="name">The name of the file without its extension: <c>pptx-ppt</c> or <c>pptx-odp</c>.</param>
    /// <returns>The profile.</returns>
    /// <exception cref="ArgumentException">There is no such profile.</exception>
    /// <exception cref="CrossFormatProfileException">The file is wrong.</exception>
    public static CrossFormatProfile Load(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        using Stream stream = typeof(CrossFormatProfile).Assembly.GetManifestResourceStream(ResourcePrefix + name + ".json")
            ?? throw new ArgumentException("There is no profile '" + name + "'.", nameof(name));
        using var reader = new StreamReader(stream);
        return Parse(name, reader.ReadToEnd());
    }

    /// <summary>Reads a profile from JSON text.</summary>
    /// <param name="name">The name of the file, for messages.</param>
    /// <param name="json">The text.</param>
    /// <returns>The profile.</returns>
    /// <exception cref="CrossFormatProfileException">
    /// The text is no JSON or has an unknown property, a rule has no valid ID, description or justification, an ID is there twice or belongs to the profile of the repository, or a
    /// rule does not say where it applies.
    /// </exception>
    public static CrossFormatProfile Parse(string name, string json)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(json);
        ProfileFile file;
        try
        {
            file = JsonSerializer.Deserialize(json, ProfileJson.Default.ProfileFile) ?? throw new CrossFormatProfileException(name + ": the profile is null.");
        }
        catch (JsonException ex)
        {
            throw new CrossFormatProfileException(name + ": " + ex.Message, ex);
        }

        HashSet<string> ids = new(NormalizationProfile.Default.Rules.Select(static rule => rule.Id), StringComparer.Ordinal);
        foreach (CrossFormatRule rule in file.Rules)
        {
            string? problem = !RuleIdPattern().IsMatch(rule.Id ?? string.Empty) ? "an ID has the form NR-22-01"
                : !ids.Add(rule.Id!) ? "the ID is there twice"
                : string.IsNullOrWhiteSpace(rule.Description) || string.IsNullOrWhiteSpace(rule.Justification) ? "a rule needs a description and a justification"
                : rule.Elements.Count + rule.Attributes.Count + rule.Parts.Count + rule.Relationships.Count == 0 ? "a rule needs elements, attributes, parts or relationships, or it accepts everything"
                : null;
            if (problem is not null)
            {
                throw new CrossFormatProfileException(name + ": " + rule.Id + ": " + problem + ".");
            }
        }

        return new CrossFormatProfile(file.Chain, [.. file.Rules.OrderBy(static rule => rule.Id, StringComparer.Ordinal)]);
    }

    /// <summary>Finds the rule that accepts a difference.</summary>
    /// <param name="finding">The difference.</param>
    /// <param name="contentType">The content type of its part, if it has one.</param>
    /// <param name="losses">The losses that the chain reported.</param>
    /// <returns>The first rule in the order of the IDs, or <see langword="null"/>: then the difference is a failure.</returns>
    public CrossFormatRule? FindRule(RoundTripFinding finding, string? contentType, IReadOnlyCollection<string> losses)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(losses);
        return Rules.FirstOrDefault(rule => rule.Accepts(finding, contentType, losses));
    }

    [GeneratedRegex("^NR-[0-9]{2}-[0-9]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex RuleIdPattern();

    internal sealed record ProfileFile(int SchemaVersion, IReadOnlyList<string> Chain, string Description, IReadOnlyList<CrossFormatRule> Rules);
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(CrossFormatProfile.ProfileFile))]
internal sealed partial class ProfileJson : JsonSerializerContext;
