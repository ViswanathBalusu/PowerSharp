// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;

namespace PowerSharp;

/// <summary>A broken invariant of the document model, found by <see cref="Presentation.ValidateModel"/> (FR-DOM-008).</summary>
public sealed class ModelFinding
{
    internal ModelFinding(string invariant, string message, string suggestedFix, ElementRef[] refs)
    {
        Invariant = invariant;
        Message = message;
        SuggestedFix = suggestedFix;
        Refs = System.Array.AsReadOnly(refs);
    }

    /// <summary>Gets the ID of the invariant, <c>INV-DOM-1</c> to <c>INV-DOM-8</c> (spec 07 section 3.2).</summary>
    public string Invariant { get; }

    /// <summary>Gets what is wrong, in English.</summary>
    public string Message { get; }

    /// <summary>Gets what to do about it, in English.</summary>
    public string SuggestedFix { get; }

    /// <summary>Gets the refs of the elements concerned, at least one: the nearest page, or the deck, when the element itself has no ref.</summary>
    public IReadOnlyList<ElementRef> Refs { get; }

    /// <summary>Returns the invariant, the refs and the message.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return Invariant + " (" + string.Join(", ", Refs) + "): " + Message;
    }
}
