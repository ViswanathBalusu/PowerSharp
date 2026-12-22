// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Testing.Harness;

/// <summary>What differs at the path of an <see cref="XmlDifference"/>.</summary>
public enum DifferenceKind
{
    /// <summary>A document cannot be read: it is malformed, has a document type declaration or is nested too deep. The message is on the side that failed.</summary>
    NotWellFormed,

    /// <summary>The document elements have different names.</summary>
    RootElement,

    /// <summary>An element of the expected document has no counterpart. The path is its place in the expected document.</summary>
    MissingElement,

    /// <summary>An element of the actual document has no counterpart. The path is its place in the actual document.</summary>
    UnexpectedElement,

    /// <summary>A child has a counterpart under the same parent, but in another order. The values are the positions among the child nodes, from 1.</summary>
    ChildOrder,

    /// <summary>An attribute of the expected element is absent.</summary>
    MissingAttribute,

    /// <summary>The actual element has an attribute that the expected one lacks.</summary>
    UnexpectedAttribute,

    /// <summary>An attribute has another value.</summary>
    AttributeValue,

    /// <summary>The common attributes are in another order.</summary>
    AttributeOrder,

    /// <summary>The text differs, or is there on one side only.</summary>
    Text,

    /// <summary>The element has another prefix or other namespace declarations.</summary>
    NamespacePrefix,

    /// <summary>The whitespace between the children differs. The values are numbers of characters.</summary>
    Whitespace,

    /// <summary>The XML declaration, a comment or a processing instruction differs.</summary>
    Prolog,
}

/// <summary>One difference between two documents.</summary>
/// <param name="Path">
/// The place, for example <c>/p:sld/p:cSld/p:spTree/p:sp[3]/p:txBody/a:p[1]/a:r[2]/a:rPr@sz</c>. An index counts the siblings of the same name from 1 and is left out where there is
/// only one. Prefixes are those of the tables, whatever the document uses.
/// </param>
/// <param name="Kind">What differs.</param>
/// <param name="Expected">The expected value, or <see langword="null"/> when there is none.</param>
/// <param name="Actual">The actual value, or <see langword="null"/> when there is none.</param>
/// <param name="AcceptedByRule">The ID of the normalization rule that accepts the difference, or <see langword="null"/>: then it is a failure.</param>
public sealed record XmlDifference(string Path, DifferenceKind Kind, string? Expected, string? Actual, string? AcceptedByRule)
{
    /// <summary>Gets the start tag of the element of the expected document that the difference is in (FR-TST-098), or <see langword="null"/> when there is none.</summary>
    public string? Context { get; init; }

    /// <summary>Gets the difference as one line.</summary>
    /// <returns>The path, the kind and both values.</returns>
    public override string ToString()
    {
        return Path + ": " + Kind + ", expected " + Show(Expected) + ", actual " + Show(Actual) + (AcceptedByRule is null ? string.Empty : " (accepted by " + AcceptedByRule + ")");
    }

    private static string Show(string? value)
    {
        const int Longest = 200;
        return value is null ? "nothing" : "\"" + (value.Length > Longest ? value[..Longest] + "..." : value) + "\"";
    }
}

/// <summary>How two documents are compared.</summary>
/// <param name="Profile">The rules and tables.</param>
/// <param name="MaxDifferences">The number of failures after which the comparison stops (FR-TST-119). Accepted differences never count against it.</param>
public sealed record XmlDiffOptions(NormalizationProfile Profile, int MaxDifferences = 1000)
{
    /// <summary>Gets the content type of the part, for rules that are limited to some content types.</summary>
    public string? ContentType { get; init; }

    /// <summary>
    /// Gets the function that gives the key of a relationship ID of the expected document: a text that is equal for two relationships with the same source, type and target
    /// (FR-TST-091), or <see langword="null"/> for an ID that the part does not have. Without it, IDs are compared as written.
    /// </summary>
    public Func<string, string?>? ExpectedRelationships { get; init; }

    /// <summary>Gets the same function for the actual document.</summary>
    public Func<string, string?>? ActualRelationships { get; init; }
}

/// <summary>The outcome of a comparison.</summary>
public sealed class XmlDiffResult
{
    internal XmlDiffResult(IReadOnlyList<XmlDifference> differences, IReadOnlyDictionary<string, int> acceptedCounts, bool isTruncated)
    {
        Failures = [.. differences.Where(static d => d.AcceptedByRule is null)];
        Accepted = [.. differences.Where(static d => d.AcceptedByRule is not null)];
        AcceptedCounts = acceptedCounts;
        IsTruncated = isTruncated;
    }

    /// <summary>Gets the differences that no rule accepts, in document order; what only the actual document has follows the other children of its parent.</summary>
    public IReadOnlyList<XmlDifference> Failures { get; }

    /// <summary>Gets the accepted differences, each with its rule. At most <see cref="XmlDiffOptions.MaxDifferences"/> are listed; <see cref="AcceptedCounts"/> counts all.</summary>
    public IReadOnlyList<XmlDifference> Accepted { get; }

    /// <summary>Gets the number of accepted differences by rule ID.</summary>
    public IReadOnlyDictionary<string, int> AcceptedCounts { get; }

    /// <summary>Gets a value indicating whether the comparison stopped at <see cref="XmlDiffOptions.MaxDifferences"/>, so that there are more failures than are listed.</summary>
    public bool IsTruncated { get; }

    /// <summary>Gets a value indicating whether the documents are the same apart from accepted differences.</summary>
    public bool IsEquivalent => Failures.Count == 0 && !IsTruncated;

    /// <summary>Gets a report for a test message: the failures, one on each line, and the accepted differences as counts.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        const int Listed = 20;
        StringBuilder text = new();
        text.Append(CultureInfo.InvariantCulture, $"{Failures.Count}{(IsTruncated ? " or more" : string.Empty)} differences");
        foreach (XmlDifference failure in Failures.Take(Listed))
        {
            text.Append('\n').Append("  ").Append(failure);
        }

        if (Failures.Count > Listed)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n  and {Failures.Count - Listed} more");
        }

        if (AcceptedCounts.Count > 0)
        {
            text.Append("\naccepted: ").AppendJoin(", ", AcceptedCounts.OrderBy(static p => p.Key, StringComparer.Ordinal).Select(static p => string.Create(CultureInfo.InvariantCulture, $"{p.Key} x{p.Value}")));
        }

        return text.ToString();
    }
}

/// <summary>
/// Compares two XML documents by meaning (T36.03.03, spec 36 section 6.1, FR-TST-110 to FR-TST-120): every difference is found, and each is either accepted by a named
/// normalization rule or a failure.
/// </summary>
/// <remarks>
/// <para>
/// <b>Alignment.</b> Children are paired by equal content first, then by name in order. The content hash used for this only chooses pairs: every pair is compared member by
/// member, so a hash collision can make a report longer but can never hide a difference. A pair out of sequence is a <see cref="DifferenceKind.ChildOrder"/> difference.
/// </para>
/// <para>
/// <b>Relationship IDs.</b> A typed ID is compared through its target even when both sides write the same ID. An attribute that the tables do not type, but whose equal values are
/// IDs of relationships with different targets, is a failure too: it is most likely a reference that now leads elsewhere.
/// </para>
/// <para>
/// The time is linear in the size of the documents, apart from a binary search for each child of an element whose children do not line up.
/// </para>
/// </remarks>
public static class XmlSemanticDiff
{
    /// <summary>Compares two documents.</summary>
    /// <param name="expected">The expected document.</param>
    /// <param name="actual">The actual document.</param>
    /// <param name="options">The rules and the relationship mapping.</param>
    /// <returns>All differences. A document that cannot be read is a failure of the kind <see cref="DifferenceKind.NotWellFormed"/>, not an exception.</returns>
    public static XmlDiffResult Compare(Stream expected, Stream actual, XmlDiffOptions options)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        return Compare(filter => NormalizedXmlReader.Read(expected, filter), filter => NormalizedXmlReader.Read(actual, filter), options);
    }

    /// <summary>Compares two documents given as text.</summary>
    /// <param name="expected">The expected document.</param>
    /// <param name="actual">The actual document.</param>
    /// <param name="options">The rules and the relationship mapping; <see langword="null"/> for the profile of the repository and IDs as written.</param>
    /// <returns>All differences.</returns>
    public static XmlDiffResult Compare(string expected, string actual, XmlDiffOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        return Compare(
            filter => NormalizedXmlReader.Read(new StringReader(expected), filter),
            filter => NormalizedXmlReader.Read(new StringReader(actual), filter),
            options ?? new XmlDiffOptions(NormalizationProfile.Default));
    }

    /// <summary>Fails the test when two documents differ in anything but accepted differences (FR-TST-120). The message lists the differences with their paths.</summary>
    /// <param name="expected">The expected document.</param>
    /// <param name="actual">The actual document.</param>
    /// <param name="options">The rules and the relationship mapping; <see langword="null"/> for the profile of the repository and IDs as written.</param>
    /// <param name="message">What was compared, put in front of the report.</param>
    /// <exception cref="AssertFailedException">The documents differ.</exception>
    public static void AssertEquivalent(string expected, string actual, XmlDiffOptions? options = null, string? message = null)
    {
        XmlDiffResult result = Compare(expected, actual, options);
        if (!result.IsEquivalent)
        {
            Assert.Fail((message is null ? string.Empty : message + ": ") + result);
        }
    }

    private static XmlDiffResult Compare(Func<Predicate<XName>, NormalizedXmlTree> readExpected, Func<Predicate<XName>, NormalizedXmlTree> readActual, XmlDiffOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxDifferences, 1, nameof(options));
        Comparison comparison = new(options);

        // Reading is most of the work and the two documents do not depend on each other. Reading only looks at the profile, which does not change.
        (NormalizedXmlTree? Tree, string? Error) expected = default;
        (NormalizedXmlTree? Tree, string? Error) actual = default;
        Parallel.Invoke(() => expected = Read(readExpected, comparison), () => actual = Read(readActual, comparison));
        if (expected.Error is not null)
        {
            comparison.Fail("/", DifferenceKind.NotWellFormed, expected.Error, null);
        }

        if (actual.Error is not null)
        {
            comparison.Fail("/", DifferenceKind.NotWellFormed, null, actual.Error);
        }

        if (expected.Tree is not null && actual.Tree is not null)
        {
            comparison.Run(expected.Tree, actual.Tree);
        }

        return comparison.ToResult();
    }

    private static (NormalizedXmlTree? Tree, string? Error) Read(Func<Predicate<XName>, NormalizedXmlTree> read, Comparison comparison)
    {
        try
        {
            return (read(comparison.MayHaveElementOnlyContent), null);
        }
        catch (XmlException ex)
        {
            return (null, ex.Message);
        }
    }

    private sealed class Comparison
    {
        private readonly XmlDiffOptions _options;
        private readonly NormalizationProfile _profile;
        private readonly List<XmlDifference> _differences = [];
        private readonly Dictionary<string, int> _acceptedCounts = new(StringComparer.Ordinal);
        private readonly Dictionary<XName, ulong> _nameHashes = [];
        private readonly Dictionary<XName, bool> _unordered = [];
        private int _failures;
        private int _acceptedListed;
        private bool _stopped;

        public Comparison(XmlDiffOptions options)
        {
            _options = options;
            _profile = options.Profile;
        }

        public bool MayHaveElementOnlyContent(XName element)
        {
            return _profile.FindRule(NormalizationKind.InsignificantWhitespace, _options.ContentType, element) is not null;
        }

        public XmlDiffResult ToResult()
        {
            return new XmlDiffResult(_differences, _acceptedCounts, _stopped);
        }

        public void Run(NormalizedXmlTree expected, NormalizedXmlTree actual)
        {
            CompareProlog(expected, actual);
            if (expected.Root.Name != actual.Root.Name)
            {
                Fail("/", DifferenceKind.RootElement, _profile.Display(expected.Root.Name), _profile.Display(actual.Root.Name));
                return;
            }

            Prepare(expected.Root, _options.ExpectedRelationships);
            Prepare(actual.Root, _options.ActualRelationships);
            CompareElement(expected.Root, actual.Root);
        }

        public void Fail(string path, DifferenceKind kind, string? expected, string? actual, NormalizedXmlElement? place = null)
        {
            if (_stopped)
            {
                return;
            }

            if (_failures == _options.MaxDifferences)
            {
                // Only now is it certain that there are more failures than the cap, so a result that is not truncated is complete.
                _stopped = true;
                return;
            }

            _failures++;
            _differences.Add(new XmlDifference(path, kind, expected, actual, null) { Context = ContextOf(place) });
        }

        // Accepts the difference when a rule of the kind has the place in its scope, and reports a failure otherwise.
        private void Judge(
            NormalizationKind normalization,
            NormalizedXmlElement? place,
            string suffix,
            DifferenceKind kind,
            string? expected,
            string? actual,
            XName? attribute = null)
        {
            if (_profile.FindRule(normalization, _options.ContentType, place?.Name, attribute) is not { } rule)
            {
                Fail(PathOf(place) + suffix, kind, expected, actual, place);
                return;
            }

            _acceptedCounts[rule.Id] = _acceptedCounts.GetValueOrDefault(rule.Id) + 1;

            // Accepted differences have their own cap, so that many of them can neither push out a failure nor stop the comparison.
            if (_acceptedListed < _options.MaxDifferences)
            {
                _acceptedListed++;
                _differences.Add(new XmlDifference(PathOf(place) + suffix, kind, expected, actual, rule.Id) { Context = ContextOf(place) });
            }
        }

        private void CompareProlog(NormalizedXmlTree expected, NormalizedXmlTree actual)
        {
            if (!string.Equals(expected.Declaration, actual.Declaration, StringComparison.Ordinal))
            {
                Judge(NormalizationKind.PrologAndComments, null, string.Empty, DifferenceKind.Prolog, expected.Declaration, actual.Declaration);
            }

            if (!expected.IgnoredMarkup.SequenceEqual(actual.IgnoredMarkup, StringComparer.Ordinal))
            {
                Judge(NormalizationKind.PrologAndComments, null, string.Empty, DifferenceKind.Prolog, string.Concat(expected.IgnoredMarkup), string.Concat(actual.IgnoredMarkup));
            }
        }

        // ---- values and hashes -------------------------------------------------------------------------------------------------------------

        private void Prepare(NormalizedXmlElement element, Func<string, string?>? relationships)
        {
            ulong attributes = 0;
            foreach (NormalizedXmlAttribute attribute in element.Attributes)
            {
                attribute.Kind = _profile.GetAttributeKind(element.Name, attribute.Name);
                attribute.Canonical = Canonical(attribute, element, relationships);
                attribute.IsSchemaDefault = string.Equals(_profile.GetDefault(element.Name, attribute.Name), attribute.Canonical, StringComparison.Ordinal);
                if (!attribute.IsSchemaDefault)
                {
                    // A sum, because attributes have no order.
                    attributes += Mix(HashOf(attribute.Name) ^ (Hash(attribute.Canonical) * 31));
                }
            }

            bool unordered = IsUnordered(element.Name);
            ulong children = 0;
            foreach (NormalizedXmlNode node in element.Nodes)
            {
                if (node is NormalizedXmlElement child)
                {
                    Prepare(child, relationships);
                }
                else
                {
                    node.ContentHash = Mix(Hash(((NormalizedXmlText)node).Value));
                }

                children = unordered ? children + Mix(node.ContentHash) : Mix((children * 1_099_511_628_211) + node.ContentHash);
            }

            element.ContentHash = Mix(HashOf(element.Name) + (attributes * 3) + (children * 7));
        }

        private static string Canonical(NormalizedXmlAttribute attribute, NormalizedXmlElement element, Func<string, string?>? relationships)
        {
            return attribute.Kind switch
            {
                XmlValueKind.RelationshipId => relationships is null || attribute.Value.Length == 0
                    ? attribute.Value
                    : relationships(attribute.Value) ?? "(no relationship '" + attribute.Value + "')",
                XmlValueKind.NamespacePrefixes => ValueNormalizers.NamespaceSet(attribute.Value, element),
                XmlValueKind.QualifiedNames or XmlValueKind.QualifiedName => ValueNormalizers.QualifiedNameSet(attribute.Value, element),
                _ => ValueNormalizers.Normalize(attribute.Kind, attribute.Value),
            };
        }

        private bool IsUnordered(XName element)
        {
            if (!_unordered.TryGetValue(element, out bool unordered))
            {
                unordered = _profile.FindRule(NormalizationKind.UnorderedChildren, _options.ContentType, element) is not null;
                _unordered.Add(element, unordered);
            }

            return unordered;
        }

        private ulong HashOf(XName name)
        {
            if (!_nameHashes.TryGetValue(name, out ulong hash))
            {
                hash = Hash(name.ToString());
                _nameHashes.Add(name, hash);
            }

            return hash;
        }

        // FNV-1a over UTF-16 code units; string.GetHashCode differs from run to run, and a report must not.
        private static ulong Hash(string text)
        {
            ulong hash = 14_695_981_039_346_656_037;
            foreach (char c in text)
            {
                hash = (hash ^ c) * 1_099_511_628_211;
            }

            return hash;
        }

        private static ulong Mix(ulong value)
        {
            value ^= value >> 33;
            value *= 0xff51afd7ed558ccd;
            value ^= value >> 33;
            value *= 0xc4ceb9fe1a85ec53;
            return value ^ (value >> 33);
        }

        // ---- elements ----------------------------------------------------------------------------------------------------------------------

        private void CompareElement(NormalizedXmlElement expected, NormalizedXmlElement actual)
        {
            if (_stopped)
            {
                return;
            }

            if (!string.Equals(expected.Prefix, actual.Prefix, StringComparison.Ordinal) || !expected.NamespaceDeclarations.SequenceEqual(actual.NamespaceDeclarations))
            {
                Judge(NormalizationKind.NamespacePrefixes, expected, string.Empty, DifferenceKind.NamespacePrefix, DescribeNamespaces(expected), DescribeNamespaces(actual));
            }

            CompareAttributes(expected, actual);
            if (expected.IgnoredWhitespace != actual.IgnoredWhitespace)
            {
                Judge(
                    NormalizationKind.InsignificantWhitespace,
                    expected,
                    string.Empty,
                    DifferenceKind.Whitespace,
                    expected.IgnoredWhitespace.ToString(CultureInfo.InvariantCulture),
                    actual.IgnoredWhitespace.ToString(CultureInfo.InvariantCulture));
            }

            CompareChildren(expected, actual);
        }

        private static string DescribeNamespaces(NormalizedXmlElement element)
        {
            return string.Join(
                ' ',
                [
                    element.Prefix.Length == 0 ? "no prefix" : "prefix " + element.Prefix,
                    .. element.NamespaceDeclarations.Select(static d => (d.Key.Length == 0 ? "xmlns" : "xmlns:" + d.Key) + "=" + d.Value),
                ]);
        }

        private void CompareAttributes(NormalizedXmlElement expected, NormalizedXmlElement actual)
        {
            IReadOnlyList<NormalizedXmlAttribute> e = expected.Attributes;
            IReadOnlyList<NormalizedXmlAttribute> a = actual.Attributes;
            bool sameNames = e.Count == a.Count;
            for (int i = 0; i < e.Count && sameNames; i++)
            {
                sameNames = e[i].Name == a[i].Name;
            }

            if (sameNames)
            {
                for (int i = 0; i < e.Count; i++)
                {
                    CompareValues(expected, e[i], a[i]);
                }

                return;
            }

            var positions = new Dictionary<XName, int>(a.Count);
            for (int i = 0; i < a.Count; i++)
            {
                positions.Add(a[i].Name, i);
            }

            int last = -1;
            bool inOrder = true;
            foreach (NormalizedXmlAttribute attribute in e)
            {
                if (positions.Remove(attribute.Name, out int position))
                {
                    inOrder &= position > last;
                    last = position;
                    CompareValues(expected, attribute, a[position]);
                }
                else
                {
                    ReportSingle(expected, attribute, DifferenceKind.MissingAttribute);
                }
            }

            foreach (NormalizedXmlAttribute attribute in a)
            {
                if (positions.ContainsKey(attribute.Name))
                {
                    ReportSingle(expected, attribute, DifferenceKind.UnexpectedAttribute);
                }
            }

            if (!inOrder)
            {
                Judge(
                    NormalizationKind.AttributeOrder,
                    expected,
                    string.Empty,
                    DifferenceKind.AttributeOrder,
                    string.Join(' ', e.Select(x => _profile.Display(x.Name))),
                    string.Join(' ', a.Select(x => _profile.Display(x.Name))));
            }
        }

        private void ReportSingle(NormalizedXmlElement element, NormalizedXmlAttribute attribute, DifferenceKind kind)
        {
            string? expected = kind == DifferenceKind.MissingAttribute ? Describe(attribute) : null;
            string? actual = kind == DifferenceKind.MissingAttribute ? null : Describe(attribute);
            string suffix = "@" + _profile.Display(attribute.Name);
            if (attribute.IsSchemaDefault)
            {
                Judge(NormalizationKind.SchemaDefaults, element, suffix, kind, expected, actual, attribute.Name);
            }
            else
            {
                Fail(PathOf(element) + suffix, kind, expected, actual, element);
            }
        }

        private void CompareValues(NormalizedXmlElement element, NormalizedXmlAttribute expected, NormalizedXmlAttribute actual)
        {
            if (string.Equals(expected.Canonical, actual.Canonical, StringComparison.Ordinal))
            {
                if (!string.Equals(expected.Value, actual.Value, StringComparison.Ordinal))
                {
                    NormalizationKind accepted = expected.Kind switch
                    {
                        XmlValueKind.RelationshipId => NormalizationKind.RelationshipIds,
                        XmlValueKind.NamespacePrefixes or XmlValueKind.QualifiedNames => NormalizationKind.NamespaceSets,
                        XmlValueKind.QualifiedName => NormalizationKind.NamespacePrefixes,
                        _ => NormalizationKind.TypedValues,
                    };
                    JudgeValues(accepted, element, expected, actual);
                }
                else if (expected.Kind == XmlValueKind.Text)
                {
                    CheckUnlistedRelationship(element, expected);
                }

                return;
            }

            // Rounding has a direction: the saved value is the rounded loaded value. The other way round, precision would have appeared from nowhere.
            if (string.Equals(ValueNormalizers.RoundToModelPrecision(expected.Kind, expected.Value), actual.Canonical, StringComparison.Ordinal))
            {
                JudgeValues(NormalizationKind.ModelPrecision, element, expected, actual);
                return;
            }

            if (_profile.FindRule(NormalizationKind.Tolerance, _options.ContentType, element.Name, expected.Name) is { Tolerance: { } tolerance }
                && ValueNormalizers.IsWithinTolerance(expected.Kind, expected.Value, actual.Value, tolerance))
            {
                JudgeValues(NormalizationKind.Tolerance, element, expected, actual);
                return;
            }

            Fail(PathOf(element) + "@" + _profile.Display(expected.Name), DifferenceKind.AttributeValue, Describe(expected), Describe(actual), element);
        }

        private void JudgeValues(NormalizationKind kind, NormalizedXmlElement element, NormalizedXmlAttribute expected, NormalizedXmlAttribute actual)
        {
            Judge(kind, element, "@" + _profile.Display(expected.Name), DifferenceKind.AttributeValue, Describe(expected), Describe(actual), expected.Name);
        }

        // An equal text that names relationships with different targets on the two sides: the tables lack the type of the attribute.
        private void CheckUnlistedRelationship(NormalizedXmlElement element, NormalizedXmlAttribute attribute)
        {
            if (_options.ExpectedRelationships is null || _options.ActualRelationships is null || attribute.Value.Length == 0)
            {
                return;
            }

            string? expected = _options.ExpectedRelationships(attribute.Value);
            string? actual = _options.ActualRelationships(attribute.Value);
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
            {
                Fail(
                    PathOf(element) + "@" + _profile.Display(attribute.Name),
                    DifferenceKind.AttributeValue,
                    attribute.Value + " (the relationship leads to " + (expected ?? "nothing") + "; list the attribute as a relationshipId if it is one)",
                    attribute.Value + " (the relationship leads to " + (actual ?? "nothing") + ")",
                    element);
            }
        }

        // The value as written; with its meaning where that is not the text itself, because equal texts can mean different things then.
        private static string Describe(NormalizedXmlAttribute attribute)
        {
            return attribute.Kind is XmlValueKind.RelationshipId or XmlValueKind.NamespacePrefixes or XmlValueKind.QualifiedNames or XmlValueKind.QualifiedName
                && !string.Equals(attribute.Value, attribute.Canonical, StringComparison.Ordinal)
                    ? attribute.Value + " = " + attribute.Canonical
                    : attribute.Value;
        }

        // ---- children ----------------------------------------------------------------------------------------------------------------------

        private void CompareChildren(NormalizedXmlElement expected, NormalizedXmlElement actual)
        {
            IReadOnlyList<NormalizedXmlNode> e = expected.Nodes;
            IReadOnlyList<NormalizedXmlNode> a = actual.Nodes;

            // The common case: the same names in the same places, and at most one child that differs, so nothing can have moved.
            int differing = e.Count == a.Count ? 0 : 2;
            for (int i = 0; i < e.Count && differing < 2; i++)
            {
                differing += !SameName(e[i], a[i]) ? 2 : e[i].ContentHash == a[i].ContentHash ? 0 : 1;
            }

            if (differing < 2)
            {
                for (int i = 0; i < e.Count && !_stopped; i++)
                {
                    ComparePair(e[i], a[i]);
                }

                return;
            }

            int[] partner = Pair(e, a, out bool[] actualIsPaired);
            bool[] inPlace = LongestIncreasingRun(partner);
            for (int i = 0; i < e.Count && !_stopped; i++)
            {
                if (partner[i] < 0)
                {
                    ReportLone(e[i], isExpected: true);
                    continue;
                }

                if (!inPlace[i])
                {
                    ReportMove(expected, e[i], i + 1, partner[i] + 1);
                }

                ComparePair(e[i], a[partner[i]]);
            }

            for (int i = 0; i < a.Count && !_stopped; i++)
            {
                if (!actualIsPaired[i])
                {
                    ReportLone(a[i], isExpected: false);
                }
            }
        }

        private void ReportMove(NormalizedXmlElement parent, NormalizedXmlNode node, int expectedPosition, int actualPosition)
        {
            Judge(
                NormalizationKind.UnorderedChildren,
                parent,
                "/" + StepOf(node),
                DifferenceKind.ChildOrder,
                expectedPosition.ToString(CultureInfo.InvariantCulture),
                actualPosition.ToString(CultureInfo.InvariantCulture));
        }

        private void ComparePair(NormalizedXmlNode expected, NormalizedXmlNode actual)
        {
            if (expected is NormalizedXmlElement e && actual is NormalizedXmlElement a)
            {
                CompareElement(e, a);
                return;
            }

            string expectedText = ((NormalizedXmlText)expected).Value;
            string actualText = ((NormalizedXmlText)actual).Value;
            if (string.Equals(expectedText, actualText, StringComparison.Ordinal))
            {
                return;
            }

            NormalizedXmlElement parent = expected.Parent!;
            XmlValueKind kind = _profile.GetTextKind(parent.Name);
            string suffix = "/" + StepOf(expected);
            if (kind != XmlValueKind.Text && string.Equals(ValueNormalizers.Normalize(kind, expectedText), ValueNormalizers.Normalize(kind, actualText), StringComparison.Ordinal))
            {
                Judge(NormalizationKind.TypedValues, parent, suffix, DifferenceKind.Text, expectedText, actualText);
            }
            else
            {
                Fail(PathOf(parent) + suffix, DifferenceKind.Text, expectedText, actualText, parent);
            }
        }

        private void ReportLone(NormalizedXmlNode node, bool isExpected)
        {
            string value = node is NormalizedXmlElement element ? Summary(element) : ((NormalizedXmlText)node).Value;
            DifferenceKind kind = node is NormalizedXmlText ? DifferenceKind.Text : isExpected ? DifferenceKind.MissingElement : DifferenceKind.UnexpectedElement;
            // An empty element that only the actual document has can be one that the owning specification makes writers add.
            // A second element of the name is not one of them: it is a duplicate.
            if (!isExpected && node is NormalizedXmlElement { Attributes.Count: 0, Nodes.Count: 0 } added && node.Parent is { } parent
                && parent.Nodes.Count(sibling => sibling is NormalizedXmlElement other && other.Name == added.Name) == 1)
            {
                Judge(NormalizationKind.AddedEmptyElement, parent, "/" + StepOf(node), kind, null, value, added.Name);
                return;
            }

            Fail(PathOf(node.Parent) + "/" + StepOf(node), kind, isExpected ? value : null, isExpected ? null : value, node.Parent);
        }

        private string? ContextOf(NormalizedXmlElement? element)
        {
            const int Longest = 300;
            if (element is null)
            {
                return null;
            }

            string tag = Summary(element);
            return tag.Length > Longest ? tag[..Longest] + "..." : tag;
        }

        private string Summary(NormalizedXmlElement element)
        {
            return "<" + _profile.Display(element.Name) + string.Concat(element.Attributes.Select(x => " " + _profile.Display(x.Name) + "=\"" + x.Value + "\"")) + (element.Nodes.Count == 0 ? "/>" : ">...");
        }

        private static bool SameName(NormalizedXmlNode expected, NormalizedXmlNode actual)
        {
            return expected is NormalizedXmlElement e ? actual is NormalizedXmlElement a && e.Name == a.Name : actual is NormalizedXmlText;
        }

        // Gives for each expected node the index of its partner, or -1. Equal nodes are paired first, so that an inserted or removed sibling does not shift all that follow.
        private static int[] Pair(IReadOnlyList<NormalizedXmlNode> expected, IReadOnlyList<NormalizedXmlNode> actual, out bool[] actualIsPaired)
        {
            int[] partner = new int[expected.Count];
            Array.Fill(partner, -1);
            actualIsPaired = new bool[actual.Count];

            var byContent = new Dictionary<ulong, Queue<int>>();
            for (int i = 0; i < actual.Count; i++)
            {
                Enqueue(byContent, actual[i].ContentHash, i);
            }

            for (int i = 0; i < expected.Count; i++)
            {
                if (byContent.TryGetValue(expected[i].ContentHash, out Queue<int>? candidates) && candidates.TryPeek(out int candidate) && SameName(expected[i], actual[candidate]))
                {
                    partner[i] = candidates.Dequeue();
                    actualIsPaired[partner[i]] = true;
                }
            }

            var byName = new Dictionary<string, Queue<int>>(StringComparer.Ordinal);
            for (int i = 0; i < actual.Count; i++)
            {
                if (!actualIsPaired[i])
                {
                    Enqueue(byName, NameKey(actual[i]), i);
                }
            }

            for (int i = 0; i < expected.Count; i++)
            {
                if (partner[i] < 0 && byName.TryGetValue(NameKey(expected[i]), out Queue<int>? candidates) && candidates.TryDequeue(out int candidate))
                {
                    partner[i] = candidate;
                    actualIsPaired[candidate] = true;
                }
            }

            return partner;
        }

        private static string NameKey(NormalizedXmlNode node)
        {
            return node is NormalizedXmlElement element ? element.Name.ToString() : string.Empty;
        }

        private static void Enqueue<TKey>(Dictionary<TKey, Queue<int>> queues, TKey key, int value)
            where TKey : notnull
        {
            if (!queues.TryGetValue(key, out Queue<int>? queue))
            {
                queues.Add(key, queue = new Queue<int>());
            }

            queue.Enqueue(value);
        }

        // Marks the largest set of pairs that keeps its order; the rest has moved. So the one element that moved is reported, and not all that it passed.
        private static bool[] LongestIncreasingRun(int[] partner)
        {
            List<int> tails = [];
            int[] previous = new int[partner.Length];
            for (int i = 0; i < partner.Length; i++)
            {
                if (partner[i] < 0)
                {
                    continue;
                }

                int low = 0;
                int high = tails.Count;
                while (low < high)
                {
                    int middle = (low + high) / 2;
                    if (partner[tails[middle]] < partner[i])
                    {
                        low = middle + 1;
                    }
                    else
                    {
                        high = middle;
                    }
                }

                previous[i] = low == 0 ? -1 : tails[low - 1];
                if (low == tails.Count)
                {
                    tails.Add(i);
                }
                else
                {
                    tails[low] = i;
                }
            }

            bool[] inPlace = new bool[partner.Length];
            for (int i = tails.Count == 0 ? -1 : tails[^1]; i >= 0; i = previous[i])
            {
                inPlace[i] = true;
            }

            return inPlace;
        }

        // ---- paths -------------------------------------------------------------------------------------------------------------------------

        private string PathOf(NormalizedXmlElement? element)
        {
            if (element is null)
            {
                return "/";
            }

            List<string> steps = [];
            for (NormalizedXmlElement? current = element; current is not null; current = current.Parent)
            {
                steps.Add(StepOf(current));
            }

            steps.Reverse();
            return "/" + string.Join('/', steps);
        }

        private string StepOf(NormalizedXmlNode node)
        {
            string name = node is NormalizedXmlElement element ? _profile.Display(element.Name) : "text()";
            if (node.Parent is null)
            {
                return name;
            }

            int index = 0;
            int count = 0;
            foreach (NormalizedXmlNode sibling in node.Parent.Nodes)
            {
                if (SameName(node, sibling))
                {
                    count++;
                    if (ReferenceEquals(sibling, node))
                    {
                        index = count;
                    }
                }
            }

            return count == 1 ? name : name + "[" + index.ToString(CultureInfo.InvariantCulture) + "]";
        }
    }
}
