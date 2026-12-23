// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.RichText;

namespace PowerSharp.Shapes;

// The accessibility and identity extensions of p:cNvPr (spec 09 sections 4.3 and 5.2, T09.01.05): the decorative flag
// (adec:decorative, FR-SHP-023, SR-SHP-022), the creation ID (a16:creationId, FR-SHP-024, SR-SHP-021) and the accessible
// name shared by agents and accessible exporters (FR-SHP-030). Reading and writing the extension elements is the work of the
// non-visual property reader and the shape-tree writer (S09.02).
public abstract partial class Shape
{
    // null: the file declares no adec:decorative; otherwise its val, so that an explicit val="0" is written back (SR-SHP-022).
    private bool? _decorative;
    private Guid? _creationId;

    /// <summary>
    /// Gets or sets a value indicating whether the shape is decorative: it adds no information, so screen readers skip it and
    /// it needs no alternative text (<c>adec:decorative@val</c> in the <c>p:cNvPr</c> extension
    /// <c>{C183D7F6-B498-43B3-948B-1728B52AA6E4}</c>, FR-SHP-023); the default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// The flag is independent of <see cref="AltText"/> and <see cref="AltTextTitle"/>: setting it keeps them as they are, and
    /// they stay in the file. Clearing alternative text when marking a shape decorative is the default of the agent
    /// operation, not of this property (FR-SHP-430). Setting the flag to <see langword="false"/> on a shape that declares
    /// <c>val="1"</c> removes the declaration; an explicit <c>val="0"</c> read from a file is kept while the flag stays
    /// <see langword="false"/>.
    /// </remarks>
    public bool IsDecorative
    {
        get => _decorative == true;
        set
        {
            if (IsDecorative == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _decorative);
            _decorative = value ? true : null;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets the creation ID of the shape (<c>a16:creationId@id</c> in the <c>p:cNvPr</c> extension
    /// <c>{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}</c>, FR-SHP-024), a GUID that editors use to follow one shape across
    /// versions of a file, or <see langword="null"/> when the shape has none.
    /// </summary>
    /// <remarks>
    /// A creation ID read from a file keeps its value. Shapes that PowerSharp creates or clones get one derived from the
    /// presentation's ID seed and the new shape ID (constraint C8), so the same document built twice has the same creation
    /// IDs. The public API does not set it.
    /// </remarks>
    public Guid? CreationId
    {
        get => _creationId;
        internal set => ModelProperty.Set(this, ref _creationId, value);
    }

    /// <summary>
    /// Gives a new shape, which just got its first ID, the creation ID that follows from the seed of the presentation, the page and that ID (FR-SHP-024); a creation ID that it has stays. A rollback that gives the
    /// ID back also takes the creation ID from the shape, because the next shape with the ID gets the same one.
    /// </summary>
    /// <param name="seed">The ID seed of the presentation.</param>
    /// <param name="page">The page whose tree gave the ID, or <see langword="null"/> for another tree.</param>
    /// <param name="journal">The journal that the allocation of the ID was reported to, or <see langword="null"/>.</param>
    internal void IssueCreationId(Guid seed, SlideBase? page, IAllocatorJournal? journal)
    {
        if (_creationId is null)
        {
            journal?.IdAssigning(this, ref _creationId);
            CreationId = CreationIdGenerator.Create(seed, page, Id);
        }
    }

    /// <summary>
    /// Gets or sets the decorative flag exactly as declared: <see langword="null"/> when the shape has no
    /// <c>adec:decorative</c> element, otherwise its <c>val</c> (SR-SHP-022). The reader sets it and the writer emits the
    /// element when it is not <see langword="null"/>.
    /// </summary>
    internal bool? DeclaredDecorative
    {
        get => _decorative;
        set => ModelProperty.Set(this, ref _decorative, value);
    }

    /// <summary>
    /// Returns the name that assistive technology announces for the shape (FR-SHP-030): the alternative-text title
    /// (<see cref="AltTextTitle"/>), else the alternative text (<see cref="AltText"/>), else a summary of the shape's text,
    /// else <see cref="Name"/>. Agents and the accessible PDF and web exporters share this one rule.
    /// </summary>
    /// <returns>
    /// The first of those values that has a character other than white space, returned exactly as stored; otherwise the name,
    /// which may be empty.
    /// </returns>
    /// <remarks>
    /// A title or alternative text that is empty or only white space is skipped as if it were absent. The method does not
    /// look at <see cref="IsDecorative"/>: whether a decorative shape is announced at all is the caller's decision.
    /// </remarks>
    public string GetAccessibleName()
    {
        if (!string.IsNullOrWhiteSpace(_altTextTitle))
        {
            return _altTextTitle;
        }

        if (!string.IsNullOrWhiteSpace(_altText))
        {
            return _altText;
        }

        string? summary = GetTextSummary();
        return string.IsNullOrWhiteSpace(summary) ? _name : summary;
    }

    /// <summary>
    /// Returns a short plain-text summary of the text the shape holds, for <see cref="GetAccessibleName"/>, or
    /// <see langword="null"/> when the shape holds no text: the one-line summary of its text body when the shape kind hosts one
    /// through the text-body owner contract (<see cref="ITextBodyOwner"/>, spec 11 FR-TXT-009).
    /// </summary>
    /// <returns>The summary, or <see langword="null"/>.</returns>
    internal virtual string? GetTextSummary()
    {
        return this is ITextBodyOwner owner ? TextBodyOwner.GetSummary(owner.TextBody) : null;
    }
}
