// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.RichText;

/// <summary>
/// A field whose text PowerPoint computes: a slide number, a date and time, a header or a footer (<c>a:fld</c>,
/// <c>CT_TextField</c> of ECMA-376-1; spec 11 section 3.3, FR-TXT-002, FR-TXT-011). It contributes its cached text to agent text
/// and is atomic: a text range may enclose it but never split it (spec 11 section 3.2 invariant 5).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Id"/> (<c>a:fld@id</c>) is the GUID read from the file and keeps its value. A field created through the API gets
/// the next GUID of the presentation's deterministic generator, derived from the presentation's ID seed and a counter
/// (FR-TXT-011, constraint C8): when it is created in, or inserted into, a paragraph that belongs to a presentation, or else
/// the first time <see cref="Id"/> is read while it belongs to one. Two presentations with the same seed that create fields in
/// the same order give them the same GUIDs.
/// </para>
/// <para>
/// <see cref="CachedText"/> (<c>a:t</c>) is the value last computed; it follows the character rules of run text (spec 11
/// section 3.2 invariants 2 and 3). <see cref="Properties"/> is owned by the field from its creation and is never replaced and
/// never <see langword="null"/>.
/// </para>
/// </remarks>
public sealed partial class TextField : InlineItem
{
    private Guid? _id;
    private FieldType _type;
    private string _cachedText = string.Empty;
    private ParagraphProperties? _paragraphProperties;

    /// <summary>Initializes a detached field with an empty cached text.</summary>
    /// <param name="type">The field type, for example <see cref="FieldType.SlideNumber"/>.</param>
    /// <param name="properties">
    /// The run properties to copy, or <see langword="null"/> to declare none. The field owns a copy; <paramref name="properties"/>
    /// itself is not attached.
    /// </param>
    public TextField(FieldType type, RunProperties? properties = null)
    {
        _type = type;
        Properties = Adopt(CopyOrCreate(properties));
    }

    /// <summary>Initializes a detached field with the GUID read from a file (SR-TXT-127). For readers.</summary>
    /// <param name="id">The value of <c>a:fld@id</c>.</param>
    /// <param name="type">The field type; a missing <c>@type</c> is a type with an empty token (SR-TXT-128).</param>
    internal TextField(Guid id, FieldType type)
    {
        _id = id;
        _type = type;
        Properties = Adopt(new RunProperties());
    }

    /// <summary>
    /// Gets the GUID of the field (<c>a:fld@id</c>): the value read from the file, or one from the presentation's deterministic
    /// generator (FR-TXT-011). A field created through the API that has never belonged to a presentation has no GUID yet and
    /// returns <see cref="Guid.Empty"/>; reading it while the field belongs to a presentation assigns the next GUID.
    /// </summary>
    /// <remarks>
    /// Assigning a GUID is not a change of the model and records no change. A GUID assigned inside a transaction that is rolled back (a dry
    /// run, a rejected batch) is taken back with the rollback, so that the next run assigns the same one.
    /// </remarks>
    public Guid Id
    {
        get
        {
            EnsureId();
            return _id ?? Guid.Empty;
        }
    }

    /// <summary>
    /// Gets or sets the field type (<c>a:fld@type</c>). Any token is accepted; <see cref="FieldType.Kind"/> tells which types the
    /// model evaluates. Setting a different value records one change and marks the text body layout-dirty.
    /// </summary>
    public FieldType Type
    {
        get => _type;
        set => ModelProperty.Set(this, ref _type, value);
    }

    /// <summary>
    /// Gets or sets the text the field showed when it was last computed (<c>a:t</c>); empty when none is stored. Setting a
    /// different value records one change and marks the text body layout-dirty.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds a line or paragraph separator, a character that XML 1.0 does not allow or an unpaired surrogate; the
    /// message names the code point and its index, and nothing changes.
    /// </exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"> The value is longer than <c>Text.MaxRunLength</c> (1,048,576 UTF-16 units); PS1111 is reported and nothing changes.</exception>
    public string CachedText
    {
        get => _cachedText;
        set
        {
            TextValidation.ThrowIfInvalidRunText(value, nameof(value));
            TextLimits.RequireRunLength(this, value.Length);
            ModelProperty.Set(this, ref _cachedText, value);
        }
    }

    /// <summary>Gets the declared run properties of the field (<c>a:rPr</c>).</summary>
    public RunProperties Properties { get; }

    /// <summary>
    /// Gets the paragraph properties written inside the field (<c>a:fld/a:pPr</c>), which files rarely carry; they are kept for
    /// round trips. <see langword="null"/> when the field has none.
    /// </summary>
    public ParagraphProperties? ParagraphProperties => _paragraphProperties;

    /// <summary>Gets the length of <see cref="CachedText"/>: a field contributes its cached text to agent text (spec 11 section 6.5).</summary>
    public override int AgentLength => _cachedText.Length;

    /// <inheritdoc/>
    internal override string DiagnosticName => "TextField";

    /// <summary>Gets a value indicating whether the field has a GUID, without assigning one.</summary>
    internal bool HasId => _id is not null;

    /// <summary>
    /// Assigns the next field GUID of the presentation the field belongs to, when it has none yet; a detached field, or one
    /// whose paragraph is outside a presentation, stays without. Not a change of the model.
    /// </summary>
    internal void EnsureId()
    {
        if (_id is null && Presentation is { } presentation)
        {
            Guid id = presentation.Ids.NewFieldId();
            ModelJournal.FindAllocators(this)?.IdAssigning(this, ref _id);
            _id = id;
        }
    }

    /// <summary>Gives a field that has no GUID one that its place in a part determines, as <see cref="EnsureId"/> gives one of the presentation. Not a change of the model.</summary>
    /// <param name="id">The GUID.</param>
    internal void AssignId(Guid id)
    {
        if (_id is null)
        {
            ModelJournal.FindAllocators(this)?.IdAssigning(this, ref _id);
            _id = id;
        }
    }

    /// <summary>Sets the paragraph properties read from <c>a:fld/a:pPr</c>, or removes them. For readers.</summary>
    /// <param name="properties">A detached property set, or <see langword="null"/>.</param>
    /// <exception cref="InvalidOperationException"><paramref name="properties"/> already has an owner.</exception>
    internal void SetParagraphProperties(ParagraphProperties? properties)
    {
        SetChild(ref _paragraphProperties, properties);
    }

    /// <inheritdoc/>
    internal override void AppendAgentText(StringBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Append(_cachedText);
    }
}
