// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// The core properties of a presentation: title, creator, dates and the other Dublin Core and OPC metadata of the package
/// (<c>cp:coreProperties</c>, ECMA-376 Part 2 core properties, spec 07 section 3.7, FR-DOM-180, SR-DOM-060, SR-DOM-061).
/// </summary>
/// <remarks>
/// <para>
/// Every property is a declared value: <see langword="null"/> means that the file has no such element, which is not the same as
/// an empty string. Assigning the value a property already holds changes nothing; any other assignment records one mutation.
/// The properties of a presentation are <see cref="DocumentProperties.Core"/>; a file writer sets <see cref="Modified"/>,
/// <see cref="LastModifiedBy"/> and <see cref="Revision"/> only as the save options ask (FR-DOM-188).
/// </para>
/// <para>
/// A date keeps the offset it was given and is written in UTC to whole seconds. Elements of the part that the model does not
/// know are kept in <see cref="ModelNode.Preserved"/>.
/// </para>
/// </remarks>
public sealed class CoreProperties : ModelNode
{
    private string? _title;
    private string? _subject;
    private string? _creator;
    private string? _keywords;
    private string? _description;
    private string? _category;
    private string? _contentStatus;
    private string? _contentType;
    private string? _identifier;
    private string? _language;
    private string? _version;
    private string? _lastModifiedBy;
    private string? _revision;
    private DateTimeOffset? _created;
    private DateTimeOffset? _modified;
    private DateTimeOffset? _lastPrinted;
    private Dictionary<string, ElementLanguage>? _elementLanguages;

    /// <summary>Initializes core properties that declare nothing. <see cref="DocumentProperties"/> creates them.</summary>
    internal CoreProperties()
    {
    }

    /// <summary>Gets or sets the title of the presentation (<c>dc:title</c>), or <see langword="null"/> when absent.</summary>
    public string? Title
    {
        get => _title;
        set => ModelProperty.Set(this, ref _title, value);
    }

    /// <summary>Gets or sets the subject (<c>dc:subject</c>), or <see langword="null"/> when absent.</summary>
    public string? Subject
    {
        get => _subject;
        set => ModelProperty.Set(this, ref _subject, value);
    }

    /// <summary>Gets or sets the creator, the author of the presentation (<c>dc:creator</c>), or <see langword="null"/> when absent. Personal data (FR-DOM-189).</summary>
    public string? Creator
    {
        get => _creator;
        set => ModelProperty.Set(this, ref _creator, value);
    }

    /// <summary>Gets or sets the keywords (<c>cp:keywords</c>), or <see langword="null"/> when absent. The text is kept as given; it is not split.</summary>
    public string? Keywords
    {
        get => _keywords;
        set => ModelProperty.Set(this, ref _keywords, value);
    }

    /// <summary>Gets or sets the description, shown as the comments of the file (<c>dc:description</c>), or <see langword="null"/> when absent.</summary>
    public string? Description
    {
        get => _description;
        set => ModelProperty.Set(this, ref _description, value);
    }

    /// <summary>Gets or sets the category (<c>cp:category</c>), or <see langword="null"/> when absent.</summary>
    public string? Category
    {
        get => _category;
        set => ModelProperty.Set(this, ref _category, value);
    }

    /// <summary>Gets or sets the status of the content, for example <c>Draft</c> or <c>Final</c> (<c>cp:contentStatus</c>), or <see langword="null"/> when absent.</summary>
    public string? ContentStatus
    {
        get => _contentStatus;
        set => ModelProperty.Set(this, ref _contentStatus, value);
    }

    /// <summary>Gets or sets the type of the content (<c>cp:contentType</c>), which is a description of the kind of document and not the media type of the part, or <see langword="null"/> when absent.</summary>
    public string? ContentType
    {
        get => _contentType;
        set => ModelProperty.Set(this, ref _contentType, value);
    }

    /// <summary>Gets or sets the identifier of the resource (<c>dc:identifier</c>), or <see langword="null"/> when absent.</summary>
    public string? Identifier
    {
        get => _identifier;
        set => ModelProperty.Set(this, ref _identifier, value);
    }

    /// <summary>Gets or sets the language of the content (<c>dc:language</c>), as written, or <see langword="null"/> when absent.</summary>
    public string? Language
    {
        get => _language;
        set => ModelProperty.Set(this, ref _language, value);
    }

    /// <summary>Gets or sets the version of the content (<c>cp:version</c>), or <see langword="null"/> when absent.</summary>
    public string? Version
    {
        get => _version;
        set => ModelProperty.Set(this, ref _version, value);
    }

    /// <summary>Gets or sets the user who last modified the presentation (<c>cp:lastModifiedBy</c>), or <see langword="null"/> when absent. Personal data (FR-DOM-189).</summary>
    public string? LastModifiedBy
    {
        get => _lastModifiedBy;
        set => ModelProperty.Set(this, ref _lastModifiedBy, value);
    }

    /// <summary>
    /// Gets or sets the revision number (<c>cp:revision</c>), or <see langword="null"/> when absent. The package schema types it as
    /// a string, so a value that is not an integer is kept as it is.
    /// </summary>
    public string? Revision
    {
        get => _revision;
        set => ModelProperty.Set(this, ref _revision, value);
    }

    /// <summary>Gets or sets the date the presentation was created (<c>dcterms:created</c>), or <see langword="null"/> when absent.</summary>
    public DateTimeOffset? Created
    {
        get => _created;
        set => ModelProperty.Set(this, ref _created, value);
    }

    /// <summary>Gets or sets the date the presentation was last modified (<c>dcterms:modified</c>), or <see langword="null"/> when absent.</summary>
    public DateTimeOffset? Modified
    {
        get => _modified;
        set => ModelProperty.Set(this, ref _modified, value);
    }

    /// <summary>Gets or sets the date the presentation was last printed (<c>cp:lastPrinted</c>), or <see langword="null"/> when absent.</summary>
    public DateTimeOffset? LastPrinted
    {
        get => _lastPrinted;
        set => ModelProperty.Set(this, ref _lastPrinted, value);
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "core properties";

    /// <summary>
    /// Resets every property to absent without recording a mutation, so that <see cref="DocumentProperties.ClearBuiltIn"/> records
    /// one for the whole call. Preserved content stays.
    /// </summary>
    /// <returns><see langword="true"/> when a property held a value.</returns>
    internal bool ResetAll()
    {
        bool changed = false;
        changed |= DocumentProperties.Reset(ref _title);
        changed |= DocumentProperties.Reset(ref _subject);
        changed |= DocumentProperties.Reset(ref _creator);
        changed |= DocumentProperties.Reset(ref _keywords);
        changed |= DocumentProperties.Reset(ref _description);
        changed |= DocumentProperties.Reset(ref _category);
        changed |= DocumentProperties.Reset(ref _contentStatus);
        changed |= DocumentProperties.Reset(ref _contentType);
        changed |= DocumentProperties.Reset(ref _identifier);
        changed |= DocumentProperties.Reset(ref _language);
        changed |= DocumentProperties.Reset(ref _version);
        changed |= DocumentProperties.Reset(ref _lastModifiedBy);
        changed |= DocumentProperties.Reset(ref _revision);
        changed |= DocumentProperties.Reset(ref _created);
        changed |= DocumentProperties.Reset(ref _modified);
        changed |= DocumentProperties.Reset(ref _lastPrinted);
        return changed;
    }

    /// <summary>Creates a detached copy that declares the same values and keeps the same preserved content.</summary>
    /// <returns>The copy.</returns>
    internal CoreProperties Clone()
    {
        var copy = new CoreProperties
        {
            _title = _title,
            _subject = _subject,
            _creator = _creator,
            _keywords = _keywords,
            _description = _description,
            _category = _category,
            _contentStatus = _contentStatus,
            _contentType = _contentType,
            _identifier = _identifier,
            _language = _language,
            _version = _version,
            _lastModifiedBy = _lastModifiedBy,
            _revision = _revision,
            _created = _created,
            _modified = _modified,
            _lastPrinted = _lastPrinted,
        };
        if (_elementLanguages is not null)
        {
            copy._elementLanguages = new Dictionary<string, ElementLanguage>(_elementLanguages, StringComparer.Ordinal);
        }

        DocumentProperties.CopyPreserved(this, copy);
        return copy;
    }

    /// <summary>
    /// Records the <c>xml:lang</c> that a text element of the part carried when it was loaded (FR-PKG-202), together with the text it described.
    /// This is loader state and not a model change: it records no mutation.
    /// </summary>
    /// <param name="element">The local name of the element, for example <c>title</c>.</param>
    /// <param name="language">The <c>xml:lang</c> value, or <see langword="null"/> when the element had none, which removes the entry.</param>
    /// <param name="text">The text of the element as the model holds it.</param>
    internal void SetElementLanguage(string element, string? language, string? text)
    {
        if (language is null || text is null)
        {
            _ = _elementLanguages?.Remove(element);
            return;
        }

        _elementLanguages ??= new Dictionary<string, ElementLanguage>(StringComparer.Ordinal);
        _elementLanguages[element] = new ElementLanguage(language, text);
    }

    /// <summary>
    /// Gets the <c>xml:lang</c> to write for a text element. The tag describes the text that was loaded, so it stays only while the text is
    /// that text: a text the model changed is of a language nobody declared, and a missing tag says so truthfully where a stale one would not.
    /// Setting the property back to the loaded text (also by rolling a transaction back) brings the tag back.
    /// </summary>
    /// <param name="element">The local name of the element.</param>
    /// <param name="currentText">The text of the property now.</param>
    /// <returns>The language, or <see langword="null"/> when the element has none to write.</returns>
    internal string? GetElementLanguage(string element, string? currentText)
    {
        return currentText is not null
            && _elementLanguages is not null
            && _elementLanguages.TryGetValue(element, out ElementLanguage entry)
            && string.Equals(entry.Text, currentText, StringComparison.Ordinal)
            ? entry.Language
            : null;
    }

    private readonly record struct ElementLanguage(string Language, string Text);
}
