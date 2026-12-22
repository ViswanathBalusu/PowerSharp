// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing.Harness;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>
/// Compares two packages (T36.03.04): the sets of parts, the resolved content types and the relationships (FR-TST-091), then the XML parts with the semantic diff and all other parts
/// byte by byte (FR-TST-090). A difference that no rule of the profile accepts is a failure (FR-TST-092).
/// </summary>
/// <remarks>
/// <para>
/// A relationship is compared by its source, type, mode and target part; its ID is not compared by its text, but each ID in an XML part is compared by the relationship it names
/// (FR-TST-116). Two relationships to the same target are two relationships. Content types, part names and relationship types are compared by their exact characters. The order, the
/// compression and the time of the ZIP entries are accepted by NR-36-10; folder entries and the comment of the archive have no rule and are failures. Attributes, extra fields and
/// comments of single ZIP entries are not looked at.
/// </para>
/// </remarks>
public static class PackageComparer
{
    /// <summary>The place in a finding that concerns the package and no part.</summary>
    public const string PackagePlace = "(package)";

    /// <summary>The place in a finding that concerns the content types item.</summary>
    public const string ContentTypesPlace = "[Content_Types].xml";

    /// <summary>Compares two packages.</summary>
    /// <param name="expected">The bytes that were loaded.</param>
    /// <param name="actual">The bytes that were saved.</param>
    /// <param name="profile">The rules; <see langword="null"/> for the profile of the repository.</param>
    /// <param name="maxDifferences">The most failures that are reported for one part.</param>
    /// <returns>The failures and the accepted differences. Bytes that are no readable package are a failure, not an exception.</returns>
    public static PackageComparison Compare(byte[] expected, byte[] actual, NormalizationProfile? profile = null, int maxDifferences = 1000)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxDifferences, 1);
        Comparison comparison = new(profile ?? NormalizationProfile.Default, maxDifferences);
        PackageSnapshot? e = comparison.Read(expected, isExpected: true);
        PackageSnapshot? a = comparison.Read(actual, isExpected: false);
        if (e is not null && a is not null)
        {
            comparison.Run(e, a);
        }

        return comparison.ToResult();
    }

    /// <summary>Describes where two outputs that must be byte-identical differ.</summary>
    /// <param name="first">The first output.</param>
    /// <param name="second">The second output.</param>
    /// <returns>The parts that differ, or the offset when the difference is in the container only; <see langword="null"/> when the outputs are equal.</returns>
    public static string? DescribeByteDifference(byte[] first, byte[] second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (first.AsSpan().SequenceEqual(second))
        {
            return null;
        }

        string where = DescribeOffset(first, second);
        try
        {
            IReadOnlyDictionary<string, PackagePart> one = PackageSnapshot.Read(first).Parts;
            IReadOnlyDictionary<string, PackagePart> other = PackageSnapshot.Read(second).Parts;
            string[] parts = [.. one.Keys.Union(other.Keys, StringComparer.Ordinal)
                .Where(name => !one.TryGetValue(name, out PackagePart? x) || !other.TryGetValue(name, out PackagePart? y) || !x.Data.AsSpan().SequenceEqual(y.Data))
                .Order(StringComparer.Ordinal)];
            return where + (parts.Length == 0 ? "; the parts are equal, so it is the container or the content types" : "; parts that differ: " + string.Join(", ", parts));
        }
        catch (InvalidDataException ex)
        {
            return where + "; an output is no readable package: " + ex.Message;
        }
    }

    private static string DescribeOffset(byte[] one, byte[] other)
    {
        return string.Create(CultureInfo.InvariantCulture, $"first difference at byte {one.AsSpan().CommonPrefixLength(other)}, lengths {one.Length} and {other.Length}");
    }

    private sealed class Comparison(NormalizationProfile profile, int maxDifferences)
    {
        private readonly List<RoundTripFinding> _findings = [];
        private readonly Dictionary<string, int> _acceptedCounts = new(StringComparer.Ordinal);
        private bool _truncated;

        public PackageSnapshot? Read(byte[] data, bool isExpected)
        {
            try
            {
                return PackageSnapshot.Read(data);
            }
            catch (InvalidDataException ex)
            {
                Fail("PSH-RT-009", PackagePlace, isExpected ? "InputUnreadable" : "OutputUnreadable", isExpected ? ex.Message : null, isExpected ? null : ex.Message);
                return null;
            }
        }

        public PackageComparison ToResult()
        {
            return new PackageComparison(_findings, _acceptedCounts, _truncated);
        }

        public void Run(PackageSnapshot expected, PackageSnapshot actual)
        {
            CompareContainer(expected, actual);
            ComparePartSets(expected, actual);
            CompareContentTypes(expected, actual);
            foreach (string source in expected.Sources.Union(actual.Sources, StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                CompareRelationships(source, expected, actual);
            }

            foreach (PackagePart part in expected.Parts.Values.Where(static p => p.RelationshipSource is null).OrderBy(static p => p.Name, StringComparer.Ordinal))
            {
                if (actual.Parts.TryGetValue(part.Name, out PackagePart? other))
                {
                    CompareContent(part, other, expected.MeaningOfIds(part.Name), actual.MeaningOfIds(part.Name));
                }
            }
        }

        private static string List(IEnumerable<string> values)
        {
            return string.Join(", ", values);
        }

        private void Fail(string rule, string part, string kind, string? expected, string? actual)
        {
            _findings.Add(new RoundTripFinding(rule, part, null, kind, expected, actual, null));
        }

        // Accepts the difference when the profile has a rule of the kind, and reports a failure otherwise.
        private void Judge(NormalizationKind normalization, string rule, string part, string? contentType, string kind, string? expected, string? actual)
        {
            string? acceptedBy = profile.FindRule(normalization, contentType)?.Id;
            if (acceptedBy is not null)
            {
                _acceptedCounts[acceptedBy] = _acceptedCounts.GetValueOrDefault(acceptedBy) + 1;
            }

            _findings.Add(new RoundTripFinding(rule, part, null, kind, expected, actual, acceptedBy));
        }

        // ---- the container -----------------------------------------------------------------------------------------------------------------

        private void CompareContainer(PackageSnapshot expected, PackageSnapshot actual)
        {
            if (!string.Equals(expected.Comment, actual.Comment, StringComparison.Ordinal))
            {
                Fail("PSH-RT-010", PackagePlace, "ArchiveComment", expected.Comment, actual.Comment);
            }

            if (!expected.Directories.Order(StringComparer.Ordinal).SequenceEqual(actual.Directories.Order(StringComparer.Ordinal), StringComparer.Ordinal))
            {
                Fail("PSH-RT-010", PackagePlace, "FolderEntries", List(expected.Directories), List(actual.Directories));
            }

            // Only entries that both have: a missing one is reported as such and must not look like another order too.
            HashSet<string> common = new(expected.EntryOrder, StringComparer.Ordinal);
            common.IntersectWith(actual.EntryOrder);
            string[] expectedOrder = [.. expected.EntryOrder.Where(common.Contains)];
            string[] actualOrder = [.. actual.EntryOrder.Where(common.Contains)];
            if (!expectedOrder.AsSpan().SequenceEqual(actualOrder))
            {
                Judge(NormalizationKind.ZipContainer, "PSH-RT-010", PackagePlace, null, "EntryOrder", List(expectedOrder), List(actualOrder));
            }

            List<(PackagePart E, PackagePart A)> pairs = [.. expected.Parts.Values.Where(p => actual.Parts.ContainsKey(p.Name)).Select(p => (p, actual.Parts[p.Name]))];
            int time = pairs.FindIndex(static p => p.E.Time != p.A.Time);
            if (time >= 0)
            {
                Judge(NormalizationKind.ZipContainer, "PSH-RT-010", PackagePlace, null, "EntryTimes", Time(pairs[time].E), Time(pairs[time].A));
            }

            int size = pairs.FindIndex(static p => p.E.CompressedLength != p.A.CompressedLength && p.E.Data.AsSpan().SequenceEqual(p.A.Data));
            if (size >= 0)
            {
                Judge(NormalizationKind.ZipContainer, "PSH-RT-010", PackagePlace, null, "EntryCompression", Size(pairs[size].E), Size(pairs[size].A));
            }

            static string Time(PackagePart part)
            {
                return part.Name + " " + part.Time.ToString("s", CultureInfo.InvariantCulture);
            }

            static string Size(PackagePart part)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{part.Name} in {part.CompressedLength} bytes");
            }
        }

        private void ComparePartSets(PackageSnapshot expected, PackageSnapshot actual)
        {
            foreach (PackagePart part in OnlyIn(expected, actual))
            {
                Fail("PSH-RT-001", part.Name, "MissingPart", Describe(part), null);
            }

            foreach (PackagePart part in OnlyIn(actual, expected))
            {
                Judge(NormalizationKind.AddedPart, "PSH-RT-001", part.Name, part.ContentType, "UnexpectedPart", null, Describe(part));
            }

            // The relationships of a relationships part are reported one by one. Only the loss of an empty one would not be seen there.
            static IEnumerable<PackagePart> OnlyIn(PackageSnapshot one, PackageSnapshot other)
            {
                return one.Parts.Values
                    .Where(p => !other.Parts.ContainsKey(p.Name) && (p.RelationshipSource is null || one.RelationshipsOf(p.RelationshipSource).Count == 0))
                    .OrderBy(static p => p.Name, StringComparer.Ordinal);
            }

            static string Describe(PackagePart part)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{part.ContentType ?? "no content type"}, {part.Data.Length} bytes");
            }
        }

        // The content type of the part that a relationship adds to the package, or null when its target is not a part that only the actual package has.
        private static string? AddedPartType(PackageSnapshot expected, PackageSnapshot actual, PackageRelationship relationship)
        {
            string? target = relationship.TargetPart;
            return target is not null && !expected.Parts.ContainsKey(target) && actual.Parts.TryGetValue(target, out PackagePart? part) ? part.ContentType : null;
        }

        private void CompareContentTypes(PackageSnapshot expected, PackageSnapshot actual)
        {
            foreach (PackagePart part in expected.Parts.Values.OrderBy(static p => p.Name, StringComparer.Ordinal))
            {
                if (!actual.Parts.TryGetValue(part.Name, out PackagePart? other))
                {
                    continue;
                }

                if (!string.Equals(part.ContentType, other.ContentType, StringComparison.Ordinal))
                {
                    Fail("PSH-RT-002", part.Name, "ContentType", part.ContentType, other.ContentType);
                }
                else if (!string.Equals(part.ContentTypeForm, other.ContentTypeForm, StringComparison.OrdinalIgnoreCase))
                {
                    Judge(NormalizationKind.ContentTypeForm, "PSH-RT-002", part.Name, part.ContentType, "ContentTypeForm", part.ContentTypeForm, other.ContentTypeForm);
                }
            }

            IReadOnlyList<string> e = expected.UnusedContentTypes();
            IReadOnlyList<string> a = actual.UnusedContentTypes();
            if (!e.SequenceEqual(a, StringComparer.Ordinal))
            {
                Judge(NormalizationKind.ContentTypeForm, "PSH-RT-002", ContentTypesPlace, null, "UnusedContentTypes", List(e), List(a));
            }
        }

        // ---- relationships -----------------------------------------------------------------------------------------------------------------

        private void CompareRelationships(string source, PackageSnapshot expected, PackageSnapshot actual)
        {
            const string ContentType = "application/vnd.openxmlformats-package.relationships+xml";
            IReadOnlyList<PackageRelationship> e = expected.RelationshipsOf(source);
            IReadOnlyList<PackageRelationship> a = actual.RelationshipsOf(source);

            // Relationships are equal by key, and as often as the key is there. Among equal ones the same ID is taken first, so that only a real change of an ID is reported.
            List<PackageRelationship> rest = [.. a];
            PackageRelationship?[] partners = [.. e.Select(r => Take(rest.FindIndex(x => SameKey(x, r) && string.Equals(x.Id, r.Id, StringComparison.Ordinal))))];
            for (int i = 0; i < partners.Length; i++)
            {
                partners[i] ??= Take(rest.FindIndex(x => SameKey(x, e[i])));
                if (partners[i] is not { } partner)
                {
                    Fail("PSH-RT-003", source, "MissingRelationship", e[i].Id + " = " + e[i].Key, null);
                }
                else if (!string.Equals(e[i].Id, partner.Id, StringComparison.Ordinal) || !string.Equals(e[i].Target, partner.Target, StringComparison.Ordinal))
                {
                    Judge(NormalizationKind.RelationshipIds, "PSH-RT-003", source, ContentType, "RelationshipSpelling", e[i].Id + " = " + e[i].Target, partner.Id + " = " + partner.Target);
                }
            }

            foreach (PackageRelationship relationship in rest)
            {
                Judge(NormalizationKind.AddedPart, "PSH-RT-003", source, AddedPartType(expected, actual, relationship), "UnexpectedRelationship", null, relationship.Id + " = " + relationship.Key);
            }

            string[] expectedOrder = [.. partners.Where(static p => p is not null).Select(static p => p!.Id)];
            string[] actualOrder = [.. a.Except(rest).Select(static r => r.Id)];
            if (!expectedOrder.AsSpan().SequenceEqual(actualOrder))
            {
                Judge(NormalizationKind.RelationshipOrder, "PSH-RT-003", source, ContentType, "RelationshipOrder", List(expectedOrder), List(actualOrder));
            }

            static bool SameKey(PackageRelationship one, PackageRelationship other)
            {
                return string.Equals(one.Key, other.Key, StringComparison.Ordinal);
            }

            PackageRelationship? Take(int index)
            {
                if (index < 0)
                {
                    return null;
                }

                PackageRelationship taken = rest[index];
                rest.RemoveAt(index);
                return taken;
            }
        }

        // ---- content -----------------------------------------------------------------------------------------------------------------------

        private void CompareContent(PackagePart expected, PackagePart actual, IReadOnlyDictionary<string, string> expectedIds, IReadOnlyDictionary<string, string> actualIds)
        {
            bool sameBytes = expected.Data.AsSpan().SequenceEqual(actual.Data);
            if (!expected.IsXml && !expected.IsVml)
            {
                if (!sameBytes)
                {
                    Fail("PSH-RT-005", expected.Name, "Bytes", null, DescribeOffset(expected.Data, actual.Data));
                }

                return;
            }

            // Equal bytes say the same only while every relationship ID in them means the same.
            if (sameBytes && expectedIds.Count == actualIds.Count && expectedIds.All(x => string.Equals(actualIds.GetValueOrDefault(x.Key), x.Value, StringComparison.Ordinal)))
            {
                return;
            }

            XmlDiffOptions options = new(profile, maxDifferences)
            {
                ContentType = expected.ContentType,
                ExpectedRelationships = expectedIds.GetValueOrDefault,
                ActualRelationships = actualIds.GetValueOrDefault,
            };
            XmlDiffResult result = XmlSemanticDiff.Compare(new MemoryStream(expected.Data, writable: false), new MemoryStream(actual.Data, writable: false), options);
            if (expected.IsVml && result.Failures.Any(static f => f.Kind == DifferenceKind.NotWellFormed))
            {
                string actualText = sameBytes ? "the same bytes, but relationship IDs changed their meaning and the VML is not well-formed, so its IDs cannot be found" : DescribeOffset(expected.Data, actual.Data);
                Fail("PSH-RT-005", expected.Name, "Bytes", null, actualText);
                return;
            }

            _truncated |= result.IsTruncated;
            foreach (XmlDifference difference in result.Failures.Concat(result.Accepted))
            {
                _findings.Add(new RoundTripFinding("PSH-RT-004", expected.Name, difference.Path, difference.Kind.ToString(), difference.Expected, difference.Actual, difference.AcceptedByRule) { Context = difference.Context });
            }

            foreach ((string rule, int count) in result.AcceptedCounts)
            {
                _acceptedCounts[rule] = _acceptedCounts.GetValueOrDefault(rule) + count;
            }
        }
    }
}

/// <summary>What the comparison of two packages found.</summary>
public sealed class PackageComparison
{
    internal PackageComparison(List<RoundTripFinding> findings, Dictionary<string, int> acceptedCounts, bool isTruncated)
    {
        Failures = [.. findings.Where(static f => f.AcceptedByRule is null)];
        Accepted = [.. findings.Where(static f => f.AcceptedByRule is not null)];
        AcceptedCounts = new SortedDictionary<string, int>(acceptedCounts, StringComparer.Ordinal);
        IsTruncated = isTruncated;
    }

    /// <summary>Gets the differences that no rule accepts.</summary>
    public IReadOnlyList<RoundTripFinding> Failures { get; }

    /// <summary>Gets the differences that a rule accepts, up to the cap for each part.</summary>
    public IReadOnlyList<RoundTripFinding> Accepted { get; }

    /// <summary>Gets the number of all accepted differences by the rule that accepted them.</summary>
    public IReadOnlyDictionary<string, int> AcceptedCounts { get; }

    /// <summary>Gets whether a part has more failures than the cap, so that the list is not complete.</summary>
    public bool IsTruncated { get; }
}
