// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.Security;

/// <summary>
/// A Microsoft Purview Information Protection sensitivity label that is assigned to a presentation: the label ID, the tenant (site) ID,
/// the assignment method, the content markings and the enabled and removed flags (spec 32 section 3.1, FR-SEC-181, FR-SEC-184).
/// </summary>
/// <remarks>
/// <para>
/// A label is metadata only (spec 32 section 3.2, FR-SEC-185). Neither its existence nor any of its properties ever encrypts, marks or
/// restricts the content of a slide: <see cref="ContentMarkings"/> records what a label asks for and nothing draws it.
/// </para>
/// <para>
/// A label is identified by the pair of <see cref="Id"/> and <see cref="SiteId"/>, which never change; the collection creates labels
/// and refuses a second label with the same pair (<see cref="SensitivityLabelCollection.Set"/>). Both are GUIDs that are not empty
/// (FR-SEC-189). <see cref="Name"/>, <see cref="SetDate"/> and <see cref="ActionId"/> come from the legacy <c>MSIP_Label_*</c> properties
/// only. The <c>clbl:ext</c> extension elements of a label read from a file are kept as its <see cref="ModelNode.Preserved"/> content.
/// </para>
/// </remarks>
public sealed class SensitivityLabel : ModelNode
{
    // The mask of the markings that exist; a value with another bit is refused rather than stored.
    private const ContentMarkings AllMarkings = ContentMarkings.Header | ContentMarkings.Footer | ContentMarkings.Watermark | ContentMarkings.Encryption;

    private bool _enabled;
    private bool _removed;
    private LabelAssignmentMethod _method;
    private ContentMarkings _contentMarkings;
    private string? _name;
    private DateTimeOffset? _setDate;
    private Guid? _actionId;

    /// <summary>Initializes a detached label, enabled and not removed unless told otherwise. The collection creates labels.</summary>
    /// <param name="id">The label ID.</param>
    /// <param name="siteId">The tenant (site) ID.</param>
    /// <param name="method">The assignment method.</param>
    /// <param name="markings">The content markings.</param>
    /// <param name="enabled">The initial <see cref="Enabled"/> flag.</param>
    /// <param name="removed">The initial <see cref="Removed"/> flag.</param>
    internal SensitivityLabel(Guid id, Guid siteId, LabelAssignmentMethod method, ContentMarkings markings, bool enabled = true, bool removed = false)
    {
        Id = id;
        SiteId = siteId;
        _enabled = enabled;
        _removed = removed;
        _method = method;
        _contentMarkings = markings;
    }

    /// <summary>Gets the ID of the label (<c>id</c> of <c>clbl:label</c>), a GUID that is not empty. It does not change.</summary>
    public Guid Id { get; }

    /// <summary>Gets the ID of the tenant that defines the label (<c>siteId</c>), a GUID that is not empty. It does not change.</summary>
    public Guid SiteId { get; }

    /// <summary>
    /// Gets or sets whether the label is in force (<c>enabled</c>). <see cref="SensitivityLabelCollection.Set"/> makes a label enabled, and a
    /// caller who wants a disabled one clears the flag afterwards.
    /// </summary>
    public bool Enabled
    {
        get => _enabled;
        set => ModelProperty.Set(this, ref _enabled, value);
    }

    /// <summary>
    /// Gets or sets whether the label was removed but kept in the document (<c>removed</c>), which is the audit trail that Office expects
    /// (<see cref="LabelRemoval.MarkRemoved"/>, FR-SEC-184).
    /// </summary>
    public bool Removed
    {
        get => _removed;
        set => ModelProperty.Set(this, ref _removed, value);
    }

    /// <summary>Gets or sets how the label was assigned (<c>method</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="LabelAssignmentMethod"/>. Nothing changes.</exception>
    public LabelAssignmentMethod Method
    {
        get => _method;
        set
        {
            ModelProperty.ThrowIfUndefined(value, nameof(value));
            ModelProperty.Set(this, ref _method, value);
        }
    }

    /// <summary>Gets or sets the content markings that the label asks for (<c>contentBits</c>). They are metadata only (FR-SEC-185).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value has a bit that is no member of <see cref="Security.ContentMarkings"/>. Nothing changes.</exception>
    public ContentMarkings ContentMarkings
    {
        get => _contentMarkings;
        set
        {
            ThrowIfUnknownMarkings(value, nameof(value));
            ModelProperty.Set(this, ref _contentMarkings, value);
        }
    }

    /// <summary>Gets or sets the name of the label from the legacy <c>MSIP_Label_*_Name</c> property, or <see langword="null"/> when there is none.</summary>
    public string? Name
    {
        get => _name;
        set => ModelProperty.Set(this, ref _name, value);
    }

    /// <summary>Gets or sets the time the label was set, from the legacy <c>MSIP_Label_*_SetDate</c> property, or <see langword="null"/> when there is none.</summary>
    public DateTimeOffset? SetDate
    {
        get => _setDate;
        set => ModelProperty.Set(this, ref _setDate, value);
    }

    /// <summary>Gets or sets the ID of the labelling action from the legacy <c>MSIP_Label_*_ActionId</c> property, or <see langword="null"/> when there is none.</summary>
    public Guid? ActionId
    {
        get => _actionId;
        set => ModelProperty.Set(this, ref _actionId, value);
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "the sensitivity label " + Id.ToString("D", CultureInfo.InvariantCulture);

    /// <summary>
    /// Parses a label or tenant identifier the way FR-SEC-189 asks: 32 hexadecimal digits in the canonical 8-4-4-4-12 grouping, with or without
    /// one pair of braces, in either case, and not empty. Nothing else is accepted: no surrounding blanks, no parentheses, no other grouping.
    /// </summary>
    /// <param name="text">The text, for example the <c>id</c> attribute of <c>clbl:label</c> or the parameter of an agent operation.</param>
    /// <param name="value">The GUID, or <see cref="Guid.Empty"/> when the text is not an identifier.</param>
    /// <returns><see langword="true"/> when the text is a GUID that is not empty.</returns>
    internal static bool TryParseIdentifier([NotNullWhen(true)] string? text, out Guid value)
    {
        value = Guid.Empty;
        if (text is null)
        {
            return false;
        }

        ReadOnlySpan<char> span = text.AsSpan();
        if (span.Length == 38 && span[0] == '{' && span[37] == '}')
        {
            span = span.Slice(1, 36);
        }

        if (span.Length != 36 || !Guid.TryParseExact(span, "D", out Guid parsed) || parsed == Guid.Empty)
        {
            return false;
        }

        value = parsed;
        return true;
    }

    /// <summary>Throws when <paramref name="value"/> is the empty GUID, which is no label or tenant identifier (FR-SEC-189).</summary>
    /// <param name="value">The identifier.</param>
    /// <param name="paramName">The name of the parameter that holds it.</param>
    /// <exception cref="ArgumentException"><paramref name="value"/> is <see cref="Guid.Empty"/>.</exception>
    internal static void ThrowIfEmptyIdentifier(Guid value, string paramName)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("A label identifier and a site identifier must be GUIDs that are not empty (FR-SEC-189).", paramName);
        }
    }

    /// <summary>Throws when <paramref name="value"/> holds a bit that is no content marking.</summary>
    /// <param name="value">The markings.</param>
    /// <param name="paramName">The name of the parameter that holds them.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> has an undefined bit.</exception>
    internal static void ThrowIfUnknownMarkings(ContentMarkings value, string paramName)
    {
        if ((value & ~AllMarkings) != 0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The value has a bit that is not a content marking (FR-SEC-181).");
        }
    }
}
