// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using System.Xml.Linq;
using PowerSharp.Testing.Harness;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML.RoundTrip;

/// <summary>
/// The comparison of the effects round trip (T10.03.08): <see cref="XmlSemanticDiff"/> over fragments that use the prefixes of the fixture catalog. The rules and the tables are those of
/// <c>tests/PowerSharp.Conformance/Normalizations</c>.
/// </summary>
internal static class EffectSemanticComparer
{
    /// <summary>The most differences that one comparison reports.</summary>
    public const int MaxDifferences = 25;

    // The schema defaults of the effects (ECMA-376 Part 1 section 20.1.8, spec 10 SR-FMT-062 to SR-FMT-069), written out here and not taken from the table of the semantic diff or
    // the code under test, so that a test can check both and that the fixtures cover each default.
    // The key is element@attribute, with the schema default in the normalized lexical form (booleans as 1 and 0), both local names in the DrawingML namespace.
    private static readonly Dictionary<string, string> s_defaults = new(StringComparer.Ordinal)
    {
        ["blur@rad"] = "0",
        ["blur@grow"] = "1",
        ["glow@rad"] = "0",
        ["innerShdw@blurRad"] = "0",
        ["innerShdw@dist"] = "0",
        ["innerShdw@dir"] = "0",
        ["outerShdw@blurRad"] = "0",
        ["outerShdw@dist"] = "0",
        ["outerShdw@dir"] = "0",
        ["outerShdw@sx"] = "100000",
        ["outerShdw@sy"] = "100000",
        ["outerShdw@kx"] = "0",
        ["outerShdw@ky"] = "0",
        ["outerShdw@algn"] = "b",
        ["outerShdw@rotWithShape"] = "1",
        ["prstShdw@dist"] = "0",
        ["prstShdw@dir"] = "0",
        ["reflection@blurRad"] = "0",
        ["reflection@stA"] = "100000",
        ["reflection@stPos"] = "0",
        ["reflection@endA"] = "0",
        ["reflection@endPos"] = "100000",
        ["reflection@dist"] = "0",
        ["reflection@dir"] = "0",
        ["reflection@fadeDir"] = "5400000",
        ["reflection@sx"] = "100000",
        ["reflection@sy"] = "100000",
        ["reflection@kx"] = "0",
        ["reflection@ky"] = "0",
        ["reflection@algn"] = "b",
        ["reflection@rotWithShape"] = "1",
        ["alphaModFix@amt"] = "100000",
        ["alphaOutset@rad"] = "0",
        ["clrChange@useA"] = "1",
        ["hsl@hue"] = "0",
        ["hsl@sat"] = "0",
        ["hsl@lum"] = "0",
        ["lum@bright"] = "0",
        ["lum@contrast"] = "0",
        ["relOff@tx"] = "0",
        ["relOff@ty"] = "0",
        ["tint@hue"] = "0",
        ["tint@amt"] = "0",
        ["xfrm@sx"] = "100000",
        ["xfrm@sy"] = "100000",
        ["xfrm@kx"] = "0",
        ["xfrm@ky"] = "0",
        ["xfrm@tx"] = "0",
        ["xfrm@ty"] = "0",
        ["cont@type"] = "sib",
        ["effectDag@type"] = "sib",
    };

    /// <summary>Gets the schema defaults that count as an absent attribute, as <c>element@attribute</c> (local names in the DrawingML namespace) with the default as normalized text.</summary>
    public static IReadOnlyDictionary<string, string> Defaults => s_defaults;

    /// <summary>Parses a fragment with the prefixes of <see cref="EffectFixtureCatalog.NamespaceDeclarations"/> declared on a wrapper element.</summary>
    /// <param name="inner">The fragment: any number of elements.</param>
    /// <returns>The wrapper element, whose children are the elements of the fragment.</returns>
    public static XElement Parse(string inner)
    {
        using var reader = XmlReader.Create(new StringReader(Wrap(inner)), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XElement.Load(reader);
    }

    /// <summary>Compares two fragments.</summary>
    /// <param name="expected">The fragment that was read.</param>
    /// <param name="actual">The fragment that was written.</param>
    /// <param name="expectedRelationship">Gives the key (type, mode and target) of a relationship identifier of <paramref name="expected"/>, or <see langword="null"/> to compare the identifiers as written.</param>
    /// <param name="actualRelationship">The same for <paramref name="actual"/>.</param>
    /// <returns>The differences, each as a path (of which <c>w</c> is the wrapper element) and the two values; empty when the fragments are semantically equal.</returns>
    public static IReadOnlyList<string> Compare(string expected, string actual, Func<string, string>? expectedRelationship = null, Func<string, string>? actualRelationship = null)
    {
        XmlDiffOptions options = new(NormalizationProfile.Default, MaxDifferences) { ExpectedRelationships = expectedRelationship, ActualRelationships = actualRelationship };
        return [.. XmlSemanticDiff.Compare(Wrap(expected), Wrap(actual), options).Failures.Select(static d => d.ToString())];
    }

    private static string Wrap(string inner)
    {
        return "<w " + EffectFixtureCatalog.NamespaceDeclarations + ">" + inner + "</w>";
    }
}
