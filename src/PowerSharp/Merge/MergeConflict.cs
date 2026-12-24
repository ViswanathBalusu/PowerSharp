// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;

namespace PowerSharp.Diffing;

/// <summary>What became of a conflict in the merged deck.</summary>
public enum MergeResolution
{
    /// <summary>Nothing: the policy is <see cref="MergePolicy.Fail"/>, and there is no merged deck.</summary>
    Unresolved,

    /// <summary>The merged deck has the value of ours.</summary>
    Ours,

    /// <summary>The merged deck has the value of theirs.</summary>
    Theirs,

    /// <summary>The merged deck has ours and a copy of the shape or slide of theirs.</summary>
    Both,
}

/// <summary>
/// Something that a merge could not decide on its own (spec 40 FR-ENH-006): both sides changed the same property of the same element in different ways, one side deleted what the other
/// edited, or theirs has a change that the merge cannot carry over.
/// </summary>
/// <remarks>The values come from the decks: treat them as untrusted data.</remarks>
public sealed class MergeConflict
{
    /// <summary>The <see cref="Property"/> of a conflict about an element as a whole or about content that has no property of its own.</summary>
    internal const string Content = "content";

    /// <summary>The <see cref="Property"/> of a conflict about whether an element exists.</summary>
    internal const string Existence = "exists";

    internal MergeConflict(DiffElementKind elementKind, string property)
    {
        ElementKind = elementKind;
        Property = property;
    }

    /// <summary>Gets the kind of the element.</summary>
    public DiffElementKind ElementKind { get; }

    /// <summary>
    /// Gets what the conflict is about, such as <c>fill</c> or <c>notes.text</c>: a property path as in <see cref="DiffChange.PropertyPath"/>, <c>exists</c> when one side deleted the
    /// element, or <c>content</c> for the element as a whole.
    /// </summary>
    public string Property { get; }

    /// <summary>Gets the ref of the element in the base deck, or <see langword="null"/> when it is not there.</summary>
    public ElementRef? BaseRef { get; internal init; }

    /// <summary>Gets the ref of the element in ours, or <see langword="null"/> when it is not there.</summary>
    public ElementRef? OursRef { get; internal init; }

    /// <summary>Gets the ref of the element in theirs, or <see langword="null"/> when it is not there.</summary>
    public ElementRef? TheirsRef { get; internal init; }

    /// <summary>Gets the value in the base deck. JSON null means not set.</summary>
    public JsonElement BaseValue { get; internal init; }

    /// <summary>Gets the value in ours. JSON null means not set.</summary>
    public JsonElement OursValue { get; internal init; }

    /// <summary>Gets the value in theirs. JSON null means not set.</summary>
    public JsonElement TheirsValue { get; internal init; }

    /// <summary>Gets a value indicating whether the merge cannot carry the change of theirs over. The merged deck then has the value of ours, whatever the policy is.</summary>
    public bool IsUnsupported { get; internal init; }

    /// <summary>Gets which side the merged deck follows.</summary>
    public MergeResolution Resolution { get; internal set; }

    /// <inheritdoc/>
    public override string ToString()
    {
        return Property + " of " + (OursRef ?? TheirsRef ?? BaseRef ?? ElementRef.Deck) + ": " + Resolution;
    }
}
