// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>
/// The place that preserved children get in the elements of the settings parts (<c>p:presentationPr</c> and <c>p:viewPr</c>, spec 21 section 5.2, FR-PPTX-100,
/// FR-PPTX-137): the anchors of a payload count slots of the schema order of a container, not the children of the file, so that a writer can put each payload back
/// in front of the known child it stood before whatever children the model writes.
/// </summary>
/// <remarks>
/// <para>
/// A container has a base and its known children have slots: the child at position <c>i</c> of the schema order of a container with base <c>b</c> has the slot
/// <c>b + i</c>. A preserved element of the schema (<c>p:htmlPubPr</c>, say) sits at <c>BeforeChild</c> of its own slot, and an unknown child sits at
/// <c>BeforeChild</c> of the slot after the last known child read in front of it, so the write of gap <c>g</c> (<see cref="PreservedXmlEmitter.WriteGap"/>) is the place in
/// front of the known child with slot <c>g</c>, and behind the one with slot <c>g - 1</c>. Containers that hold their payloads on one model node use different bases (0, 100, 200
/// and so on) so that their slots never meet.
/// </para>
/// <para>A cursor belongs to one read of one part on one thread.</para>
/// </remarks>
internal sealed class SettingsGapCursor
{
    private int _base;
    private int _last = -1;
    private int _forced = -1;

    /// <summary>
    /// Gets or sets the offset that is added to every anchor the cursor gives, or <see langword="null"/> for none. The anchors of a node that has known children of its own (the guides of a
    /// slide view) follow those children when one is inserted or removed (<see cref="PowerSharp.PreservedContent"/>); a mapper that keeps its slots far above any child count and adds the
    /// current child count here can name the same slot again at any later time by adding the then current count.
    /// </summary>
    public Func<int>? Bias { get; set; }

    /// <summary>Gets the gap of an unknown child that is read now: the slot after the last known child of the container.</summary>
    public int Gap => _base + _last + 1;

    /// <summary>The child-index map that a recorder frame takes: it ignores the index of the child and gives the slot that the reader chose.</summary>
    /// <param name="childIndex">The position of the child among the elements of its container; not used.</param>
    /// <returns>The slot to anchor the child at.</returns>
    public int Map(int childIndex)
    {
        return (_forced >= 0 ? _forced : Gap) + (Bias?.Invoke() ?? 0);
    }

    /// <summary>Notes that the known child with the slot was read, so that unknown children after it anchor behind it.</summary>
    /// <param name="slot">The slot of the child.</param>
    public void Known(int slot)
    {
        _last = slot - _base;
    }

    /// <summary>Starts a container with a base of its own; the previous container is current again when the scope is disposed.</summary>
    /// <param name="containerBase">The base of the container.</param>
    /// <returns>The scope.</returns>
    public Scope Enter(int containerBase)
    {
        var scope = new Scope(this, _base, _last);
        _base = containerBase;
        _last = -1;
        return scope;
    }

    /// <summary>Keeps a child of the container as raw XML at the slot (a preserved element of the schema), or at the gap when the slot is negative (an unknown child).</summary>
    /// <param name="recorder">The recorder of the part.</param>
    /// <param name="child">The child as the dispatcher gives it.</param>
    /// <param name="reader">The reader, on the start tag of the child.</param>
    /// <param name="slot">The slot of the child, or -1 for an unknown child.</param>
    public void Preserve(PreservedXmlRecorder recorder, in PptxUnhandledChild child, PptxPartReader reader, int slot)
    {
        _forced = slot;
        try
        {
            recorder.OnUnhandledChild(in child, reader);
        }
        finally
        {
            _forced = -1;
        }

        if (slot >= 0)
        {
            Known(slot);
        }
    }

    /// <summary>The state to go back to when a container ends.</summary>
    public readonly struct Scope : IDisposable
    {
        private readonly SettingsGapCursor _cursor;
        private readonly int _base;
        private readonly int _last;

        internal Scope(SettingsGapCursor cursor, int containerBase, int last)
        {
            _cursor = cursor;
            _base = containerBase;
            _last = last;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _cursor._base = _base;
            _cursor._last = _last;
        }
    }
}

/// <summary>What the two settings part mappers share: the facts that they note about the elements they read, and a diagnostic of their own.</summary>
internal static class SettingsPartSupport
{
    // PS0430 is owned by chapter 04, whose descriptors the PowerSharp assembly cannot see; the value reader declares its PS04xx codes the same way.
    private static readonly DiagnosticDescriptor s_zeroDenominator = new(
        DiagnosticCode.Parse("PS0430", CultureInfo.InvariantCulture),
        "ZeroDenominator",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A CT_Ratio has a zero denominator; treated as 1/1."),
        "ps0430");

    private static readonly DiagnosticDescriptor s_invalidValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    // The nodes whose element stood in the file, even when it declared nothing: a file with <p:showPr/> is written with it again.
    private static readonly ConditionalWeakTable<ModelNode, object> s_elements = new();

    private static readonly object s_marker = new();

    /// <summary>Notes that the element of a node was in the file.</summary>
    /// <param name="node">The node of the element.</param>
    internal static void NoteElement(ModelNode node)
    {
        _ = s_elements.GetValue(node, static _ => s_marker);
    }

    /// <summary>Tells whether the element of a node was in the file.</summary>
    /// <param name="node">The node of the element.</param>
    /// <returns><see langword="true"/> when the reader noted the element.</returns>
    internal static bool WasInFile(ModelNode node)
    {
        return s_elements.TryGetValue(node, out _);
    }

    /// <summary>Reports a zero denominator of a <c>CT_Ratio</c> read from the element the reader is on, once per part (PS0430).</summary>
    /// <param name="reader">The reader.</param>
    internal static void ReportZeroDenominator(PptxPartReader reader)
    {
        reader.Report(s_zeroDenominator, deduplicationKey: "PS0430");
    }

    /// <summary>Reports PS0410 for an attribute of the element the reader is on whose value is not one of the schema.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader.</param>
    /// <param name="attribute">The attribute name.</param>
    internal static void ReportInvalid(PptxReadContext context, PptxPartReader reader, string attribute)
    {
        context.Scope.Diagnostics.Report(s_invalidValue, reader.CurrentLocation(attribute), default, attribute);
    }
}
