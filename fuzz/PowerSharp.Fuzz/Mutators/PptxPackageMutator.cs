// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Targets;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// The structure-aware mutator for <see cref="FuzzInputFormat.Pptx"/> inputs (T21.18.01, TR-PPTX-012, FR-TST-212): it reads a corpus package as an OPC
/// package of a presentation and edits what a PPTX reader depends on, in six families.
/// </summary>
/// <remarks>
/// <list type="number">
/// <item><description><b>ZIP entries</b>: removes, duplicates, renames, reorders and swaps the parts, adds parts nothing leads to, copies the content of one part into
/// another, changes and cuts the bytes of a part (<see cref="PptxEntryOperations"/>).</description></item>
/// <item><description><b>Content types</b>: changes, removes, adds and repeats the <c>Default</c> and <c>Override</c> items, and removes the part
/// (<see cref="PptxOpcOperations"/>).</description></item>
/// <item><description><b>Relationships</b>: changes types, targets, modes and identifiers, adds long lists and circles, removes relationships and their parts
/// (<see cref="PptxOpcOperations"/>).</description></item>
/// <item><description><b>XML structure</b>: the XML mutator on a part, and edits of the tree of PresentationML (shapes that repeat, containers that are missing, children
/// out of order, deep groups, grafts between parts; <see cref="PptxXmlOperations"/>).</description></item>
/// <item><description><b>Attribute values</b>: boundary values of the simple types, tokens of enumerations, identifiers of relationships and numbers at the edge of a range
/// (<see cref="PptxXmlOperations"/>).</description></item>
/// <item><description><b>MCE blocks</b>: <c>mc:AlternateContent</c> with its choices and fallback, <c>mc:Ignorable</c> and the other directives, extension content, and blocks that are
/// out of place or nest deeply (<see cref="PptxXmlOperations"/>).</description></item>
/// </list>
/// <para>
/// Each call applies one operation, sometimes two or three, drawn from a table in which the six families have the weights that follow the size of what a reader does with
/// them. With a probability of <c>containerPercent</c> a call hands the input to <see cref="ZipMutator"/> instead, which damages the ZIP structure itself. Input that is no archive
/// is replaced by one of the seed packages half of the time (the other half goes to the ZIP mutator), so a campaign that starts from noise still reaches the parts.
/// </para>
/// <para>
/// The mutator is stateless; the output is a function of the input and of the generator of the context, so a seed reproduces a run. The result is at most
/// <see cref="MutationContext.MaxLength"/> bytes: parts that were written stored are compressed when the package would be longer, and an operation whose result does not fit is
/// dropped.
/// </para>
/// </remarks>
public sealed class PptxPackageMutator : IMutator
{
    /// <summary>The probability, in percent, that a call damages the ZIP structure instead of editing the package.</summary>
    public const int DefaultContainerPercent = 12;

    private static readonly ZipMutator s_zip = new();

    // The weights follow the size of what a reader does with each family: relationships and attribute values the most, then the XML of the parts, the MCE blocks,
    // the ZIP entries and the content types. The order of the table and the weights are part of what a seed reproduces.
    private static readonly (PptxOperation Operation, int Weight)[] s_table =
    [
        (PptxEntryOperations.RemovePart, 2),
        (PptxEntryOperations.DuplicatePart, 2),
        (PptxEntryOperations.RenamePart, 2),
        (PptxEntryOperations.SwapPartNames, 1),
        (PptxEntryOperations.ReorderParts, 1),
        (PptxEntryOperations.AddOrphanPart, 2),
        (PptxEntryOperations.CopyContentAcross, 2),
        (PptxEntryOperations.GarblePart, 1),
        (PptxEntryOperations.TruncatePart, 1),

        (PptxOpcOperations.ChangeContentType, 3),
        (PptxOpcOperations.RemoveContentType, 1),
        (PptxOpcOperations.AddOverride, 2),
        (PptxOpcOperations.ChangeDefaultExtension, 1),
        (PptxOpcOperations.ConflictingContentType, 1),
        (PptxOpcOperations.MutateContentTypesXml, 2),
        (PptxOpcOperations.RemoveContentTypesPart, 1),

        (PptxOpcOperations.ChangeRelationshipType, 4),
        (PptxOpcOperations.RetargetRelationship, 4),
        (PptxOpcOperations.ChangeTargetMode, 1),
        (PptxOpcOperations.ChangeRelationshipId, 2),
        (PptxOpcOperations.RemoveRelationshipAttribute, 1),
        (PptxOpcOperations.AddRelationships, 4),
        (PptxOpcOperations.RemoveRelationship, 2),
        (PptxOpcOperations.SwapRelationshipTargets, 1),
        (PptxOpcOperations.CreateRelationshipsPart, 2),
        (PptxOpcOperations.RemoveRelationshipsPart, 1),
        (PptxOpcOperations.MutateRelationshipsXml, 2),

        (PptxXmlOperations.MutateXmlStructure, 8),
        (PptxXmlOperations.EditTree, 9),
        (PptxXmlOperations.ChangeAttributeValues, 17),
        (PptxXmlOperations.EditMarkupCompatibility, 14),
    ];

    private static readonly int s_totalWeight = s_table.Sum(static entry => entry.Weight);
    private readonly int _containerPercent;

    /// <summary>Initializes a mutator with <see cref="DefaultContainerPercent"/>.</summary>
    public PptxPackageMutator()
        : this(DefaultContainerPercent)
    {
    }

    /// <summary>Initializes a mutator.</summary>
    /// <param name="containerPercent">The probability, from 0 to 100, that a call damages the ZIP structure with <see cref="ZipMutator"/> instead of editing the package. 0 gives only package edits.</param>
    public PptxPackageMutator(int containerPercent)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(containerPercent);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(containerPercent, 100);
        _containerPercent = containerPercent;
    }

    /// <summary>Gets the number of operations of the table, repetitions included.</summary>
    internal static int OperationCount => s_table.Length;

    /// <inheritdoc/>
    public string Name => "pptx-package";

    /// <inheritdoc/>
    public MutatorKind Kind => MutatorKind.Structure;

    /// <inheritdoc/>
    public bool AppliesTo(FuzzInputFormat format)
    {
        return format == FuzzInputFormat.Pptx;
    }

    /// <inheritdoc/>
    public byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        FuzzRandom random = context.Random;
        ReadOnlySpan<byte> bounded = input[..Math.Min(input.Length, context.MaxLength)];
        var package = PptxPackage.TryParse(bounded);
        if (package is null)
        {
            if (random.OneIn(2))
            {
                return s_zip.Mutate(bounded, context);
            }

            package = PptxPackage.TryParse(PptxSeedPackages.Templates[random.Next(PptxSeedPackages.Templates.Count)].Span)!;
        }
        else if (random.Next(100) < _containerPercent)
        {
            return s_zip.Mutate(bounded, context);
        }

        int count = random.OneIn(4) ? (random.OneIn(4) ? 3 : 2) : 1;
        bool changed = false;
        for (int i = 0; i < count; i++)
        {
            changed |= ApplyOne(package, context);
        }

        if (!changed)
        {
            return s_zip.Mutate(bounded, context);
        }

        return package.Write(context.MaxLength) ?? bounded.ToArray();
    }

    /// <summary>Applies one operation of the table, and tries others when the package has nothing the first applies to.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when an operation changed the package.</returns>
    internal static bool ApplyOne(PptxPackage package, MutationContext context)
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            if (Pick(context.Random)(package, context))
            {
                return true;
            }
        }

        return false;
    }

    private static PptxOperation Pick(FuzzRandom random)
    {
        int ticket = random.Next(s_totalWeight);
        foreach ((PptxOperation operation, int weight) in s_table)
        {
            if (ticket < weight)
            {
                return operation;
            }

            ticket -= weight;
        }

        return s_table[0].Operation;
    }
}
