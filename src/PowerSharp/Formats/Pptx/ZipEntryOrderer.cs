// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;

namespace PowerSharp.Formats.Pptx;

/// <summary>What a ZIP entry of a PPTX-family package holds.</summary>
internal enum ZipEntryKind
{
    /// <summary>The content-types stream <c>[Content_Types].xml</c>.</summary>
    ContentTypes = 0,

    /// <summary>The package relationships, <c>_rels/.rels</c>.</summary>
    PackageRelationships,

    /// <summary>The relationships part of a part (<see cref="ZipEntryPlan.Part"/> is the part that owns the relationships).</summary>
    PartRelationships,

    /// <summary>A part.</summary>
    Part,
}

/// <summary>One entry of the archive in the order in which it is written (spec 21 section 6.7).</summary>
/// <param name="ItemName">The name of the ZIP item, without a leading slash.</param>
/// <param name="Kind">What the entry holds.</param>
/// <param name="Part">The part that the entry is or whose relationships it is; <c>default</c> for the content types and the package relationships.</param>
internal readonly record struct ZipEntryPlan(string ItemName, ZipEntryKind Kind, PartName Part);

/// <summary>A part that the writer is about to emit, as the orderer needs to know it.</summary>
/// <param name="Name">The name of the part, which is never a relationships part.</param>
/// <param name="Targets">The parts that the part relates to, in the order of its relationships part as it is written (ascending identifiers, SR-PPTX-003); targets that are not parts of the package and external targets are left out or ignored.</param>
/// <param name="HasRelationships"><see langword="true"/> when the part has a relationships part to write.</param>
internal readonly record struct ZipOrderPart(PartName Name, ImmutableArray<PartName> Targets, bool HasRelationships);

/// <summary>
/// Decides the order of the entries of the archive that a PPTX-family save writes and the timestamp that they carry (spec 21 section 6.7,
/// FR-PPTX-066).
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> <see cref="Order"/> follows section 6.7 step by step; every part is preceded by its relationships part when it has one.
/// </para>
/// <list type="number">
/// <item><description><c>[Content_Types].xml</c>.</description></item>
/// <item><description><c>_rels/.rels</c>, when the package has relationships.</description></item>
/// <item><description><c>docProps/core.xml</c>, <c>docProps/app.xml</c>, <c>docProps/custom.xml</c> and <c>docProps/thumbnail.jpeg</c>, in that order, those that exist (found by their names, which are fixed).</description></item>
/// <item><description>The relationships part of the main part and then the main part itself (<c>ppt/_rels/presentation.xml.rels</c>, <c>ppt/presentation.xml</c>).</description></item>
/// <item><description>The rest of the part graph from the main part, breadth first in the order of the relationships, each part preceded by its relationships part.</description></item>
/// <item><description>The parts that only the package relationships reach (custom XML items, labels, signatures), in the order of the package relationships. The relationships are taken in order and the parts they lead to are written first; the parts that those parts relate to follow, breadth first (the chapter does not say how the parts behind them are placed).</description></item>
/// <item><description>Every part that is left, in the order of <see cref="PartName.CompareTo(PartName)"/> (ordinal, ignoring the case of ASCII letters, which the chapter's "ordinal name order" is: part names that differ only in case do not exist in one package). A part that the earlier steps did not reach, such as a preserved part that only another part of step 3 relates to, is written here, so no part is lost.</description></item>
/// </list>
/// <para>
/// A target that is not in the list of parts is ignored (a relationship to a missing part is dropped before the write, PS2104), and a part is written once,
/// at its first place. The result depends only on the arguments, never on hash order or the clock (NFR-ARC-001).
/// </para>
/// <para>
/// <b>Timestamp.</b> Every entry carries the same MS-DOS date and time (FR-PPTX-066, FR-PKG-052): <see cref="CreateWriteOptions"/> gives the options of
/// <see cref="DeterministicZipWriter"/> with <see cref="ZipWriteOptions.EntryTimestamp"/> set to <c>ZipTimestamp</c>. The writer rounds the seconds
/// down to an even number and drops fractions of a second, because the format has a two-second resolution and no zone.
/// </para>
/// </remarks>
internal static class ZipEntryOrderer
{
    /// <summary>The name of the ZIP item of the content-types stream.</summary>
    public const string ContentTypesItemName = "[Content_Types].xml";

    private static readonly PartName[] s_documentProperties =
    [
        PartName.Parse("/docProps/core.xml"),
        PartName.Parse("/docProps/app.xml"),
        PartName.Parse("/docProps/custom.xml"),
        PartName.Parse("/docProps/thumbnail.jpeg"),
    ];

    /// <summary>Orders the entries of an archive (section 6.7).</summary>
    /// <param name="mainPart">The main part, the target of the <c>officeDocument</c> package relationship, or <see langword="null"/> for a package that has none (steps 4 and 5 are then empty).</param>
    /// <param name="packageTargets">The parts that the package relationships relate to, in the order of the package relationships as they are written.</param>
    /// <param name="hasPackageRelationships"><see langword="true"/> when the package has relationships, so <c>_rels/.rels</c> is written.</param>
    /// <param name="parts">The parts to write, each once, in any order.</param>
    /// <returns>The entries in the order in which they are written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parts"/> or <paramref name="packageTargets"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// A part name is <c>default</c> or names a relationships part; two parts have the same name; a part has no <see cref="ZipOrderPart.Targets"/> array
    /// (it is not initialized); or <paramref name="mainPart"/> is not one of the parts.
    /// </exception>
    public static ImmutableArray<ZipEntryPlan> Order(PartName? mainPart, IReadOnlyList<PartName> packageTargets, bool hasPackageRelationships, IReadOnlyList<ZipOrderPart> parts)
    {
        ArgumentNullException.ThrowIfNull(packageTargets);
        ArgumentNullException.ThrowIfNull(parts);
        var byName = new Dictionary<PartName, ZipOrderPart>(parts.Count);
        foreach (ZipOrderPart part in parts)
        {
            if (part.Name == default || part.Name.IsRelationshipsPart)
            {
                throw new ArgumentException("A part name is default or names a relationships part.", nameof(parts));
            }

            if (part.Targets.IsDefault)
            {
                throw new ArgumentException("The targets of the part " + part.Name.Value + " are not initialized.", nameof(parts));
            }

            if (!byName.TryAdd(part.Name, part))
            {
                throw new ArgumentException("The part " + part.Name.Value + " is listed twice.", nameof(parts));
            }
        }

        if (mainPart is { } main && !byName.ContainsKey(main))
        {
            throw new ArgumentException("The main part is not one of the parts.", nameof(mainPart));
        }

        var plan = new Plan(byName, parts.Count);
        plan.Entries.Add(new ZipEntryPlan(ContentTypesItemName, ZipEntryKind.ContentTypes, default));
        if (hasPackageRelationships)
        {
            plan.Entries.Add(new ZipEntryPlan(RelationshipPartWriter.GetItemName(null), ZipEntryKind.PackageRelationships, default));
        }

        foreach (PartName properties in s_documentProperties)
        {
            plan.Emit(properties);
        }

        if (mainPart is { } mainName)
        {
            plan.Emit(mainName);
            plan.Traverse(new Queue<PartName>([mainName]));
        }

        var seeds = new Queue<PartName>();
        foreach (PartName target in packageTargets)
        {
            if (plan.Emit(target))
            {
                seeds.Enqueue(target);
            }
        }

        plan.Traverse(seeds);

        var rest = new List<PartName>();
        foreach (ZipOrderPart part in parts)
        {
            if (!plan.Visited.Contains(part.Name))
            {
                rest.Add(part.Name);
            }
        }

        rest.Sort(static (left, right) => left.CompareTo(right));
        foreach (PartName name in rest)
        {
            plan.Emit(name);
        }

        return plan.Entries.ToImmutable();
    }

    /// <summary>Gives the options of the ZIP writer with <c>ZipTimestamp</c> on every entry (FR-PPTX-066).</summary>
    /// <param name="zipTimestamp">The timestamp of the entries; <c>PptxSaveOptions.ZipTimestamp</c>, which defaults to 1980-01-01 00:00:00. The kind is ignored.</param>
    /// <param name="template">The other options of the writer (compression level, Zip64 mode and so on), or <see langword="null"/> for the defaults of <see cref="ZipWriteOptions.Default"/>.</param>
    /// <returns>The options, validated.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="zipTimestamp"/> is before 1980-01-01 or after 2107-12-31 23:59:59, the range of an MS-DOS date.</exception>
    /// <exception cref="ArgumentException"><paramref name="template"/> is not valid.</exception>
    public static ZipWriteOptions CreateWriteOptions(DateTime zipTimestamp, ZipWriteOptions? template = null)
    {
        if (zipTimestamp < ZipWriteOptions.MinEntryTimestamp || zipTimestamp >= ZipWriteOptions.MaxEntryTimestamp.AddSeconds(2))
        {
            throw new ArgumentOutOfRangeException(nameof(zipTimestamp), zipTimestamp, "The timestamp must lie between 1980-01-01 and 2107-12-31, the range of an MS-DOS date.");
        }

        ZipWriteOptions options = (template ?? ZipWriteOptions.Default) with { EntryTimestamp = zipTimestamp };
        options.Validate();
        return options;
    }

    private sealed class Plan
    {
        private readonly Dictionary<PartName, ZipOrderPart> _parts;

        public Plan(Dictionary<PartName, ZipOrderPart> parts, int capacity)
        {
            _parts = parts;
            Visited = new HashSet<PartName>(capacity);
            Entries = ImmutableArray.CreateBuilder<ZipEntryPlan>(capacity * 2);
        }

        public HashSet<PartName> Visited { get; }

        public ImmutableArray<ZipEntryPlan>.Builder Entries { get; }

        /// <summary>Appends a part, preceded by its relationships part, unless it is not one of the parts or was written before.</summary>
        public bool Emit(PartName name)
        {
            if (!_parts.TryGetValue(name, out ZipOrderPart part) || !Visited.Add(part.Name))
            {
                return false;
            }

            if (part.HasRelationships)
            {
                Entries.Add(new ZipEntryPlan(RelationshipPartWriter.GetItemName(part.Name), ZipEntryKind.PartRelationships, part.Name));
            }

            Entries.Add(new ZipEntryPlan(part.Name.ToZipItemName(), ZipEntryKind.Part, part.Name));
            return true;
        }

        /// <summary>Writes the parts that the queued parts relate to, breadth first: a part is written when it is found, and queued to have its own targets followed.</summary>
        public void Traverse(Queue<PartName> queue)
        {
            while (queue.Count > 0)
            {
                ZipOrderPart current = _parts[queue.Dequeue()];
                foreach (PartName target in current.Targets)
                {
                    if (Emit(target))
                    {
                        queue.Enqueue(target);
                    }
                }
            }
        }
    }
}
