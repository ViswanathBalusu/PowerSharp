// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp;

/// <summary>
/// The extended (application) properties of a presentation: the application that wrote it, the company, the settings of the
/// file and the statistics of its content (<c>Properties</c> of the extended properties part, ECMA-376 Part 1 section 22.2,
/// spec 07 section 3.7, FR-DOM-181, FR-DOM-182, SR-DOM-062, SR-DOM-063).
/// </summary>
/// <remarks>
/// <para>
/// Every property is a declared value: <see langword="null"/> means that the file has no such element, which is not the same as
/// zero, <see langword="false"/> or an empty string. Assigning the value a property already holds changes nothing; any other
/// assignment records one mutation.
/// </para>
/// <para>
/// The statistics (<see cref="Slides"/> to <see cref="Pages"/>), <see cref="HeadingPairs"/> and <see cref="TitlesOfParts"/> are
/// read-only: they describe the content, and the file writer recomputes them when it saves, as the statistics option of the
/// save options asks (FR-DOM-182). A loaded file keeps the values it stored until then. Elements of the part that the model does
/// not know, such as <c>HLinks</c>, are kept in <see cref="ModelNode.Preserved"/>.
/// </para>
/// </remarks>
public sealed class ExtendedProperties : ModelNode
{
    private static readonly IReadOnlyList<HeadingPair> s_noHeadingPairs = Array.AsReadOnly(Array.Empty<HeadingPair>());
    private static readonly IReadOnlyList<string> s_noTitles = Array.AsReadOnly(Array.Empty<string>());

    private string? _application;
    private string? _appVersion;
    private string? _company;
    private string? _manager;
    private string? _template;
    private string? _presentationFormat;
    private string? _hyperlinkBase;
    private TimeSpan? _totalEditingTime;
    private int? _docSecurity;
    private bool? _scaleCrop;
    private bool? _linksUpToDate;
    private bool? _sharedDoc;
    private bool? _hyperlinksChanged;
    private bool? _hasDigitalSignature;
    private IReadOnlyList<HeadingPair> _headingPairs = s_noHeadingPairs;
    private IReadOnlyList<string> _titlesOfParts = s_noTitles;
    private int? _slides;
    private int? _hiddenSlides;
    private int? _notes;
    private int? _paragraphs;
    private int? _words;
    private int? _characters;
    private int? _charactersWithSpaces;
    private int? _lines;
    private int? _multimediaClips;
    private int? _pages;

    /// <summary>Initializes extended properties that declare nothing. <see cref="DocumentProperties"/> creates them.</summary>
    internal ExtendedProperties()
    {
    }

    /// <summary>Gets or sets the name of the application that wrote the file (<c>Application</c>), or <see langword="null"/> when absent.</summary>
    public string? Application
    {
        get => _application;
        set => ModelProperty.Set(this, ref _application, value);
    }

    /// <summary>Gets or sets the version of that application (<c>AppVersion</c>), as written, for example <c>16.0000</c>, or <see langword="null"/> when absent.</summary>
    public string? AppVersion
    {
        get => _appVersion;
        set => ModelProperty.Set(this, ref _appVersion, value);
    }

    /// <summary>Gets or sets the company (<c>Company</c>), or <see langword="null"/> when absent.</summary>
    public string? Company
    {
        get => _company;
        set => ModelProperty.Set(this, ref _company, value);
    }

    /// <summary>Gets or sets the manager (<c>Manager</c>), or <see langword="null"/> when absent. Personal data.</summary>
    public string? Manager
    {
        get => _manager;
        set => ModelProperty.Set(this, ref _manager, value);
    }

    /// <summary>Gets or sets the name of the template the presentation was made from (<c>Template</c>), or <see langword="null"/> when absent.</summary>
    public string? Template
    {
        get => _template;
        set => ModelProperty.Set(this, ref _template, value);
    }

    /// <summary>Gets or sets the intended output format, for example <c>Widescreen</c> or <c>On-screen Show (4:3)</c> (<c>PresentationFormat</c>), or <see langword="null"/> when absent.</summary>
    public string? PresentationFormat
    {
        get => _presentationFormat;
        set => ModelProperty.Set(this, ref _presentationFormat, value);
    }

    /// <summary>Gets or sets the base that relative hyperlinks are resolved against (<c>HyperlinkBase</c>), or <see langword="null"/> when absent.</summary>
    public string? HyperlinkBase
    {
        get => _hyperlinkBase;
        set => ModelProperty.Set(this, ref _hyperlinkBase, value);
    }

    /// <summary>
    /// Gets or sets the total time the presentation was edited (<c>TotalTime</c>), or <see langword="null"/> when absent. The file
    /// stores whole minutes; a writer truncates the value to them (SR-DOM-066).
    /// </summary>
    public TimeSpan? TotalEditingTime
    {
        get => _totalEditingTime;
        set => ModelProperty.Set(this, ref _totalEditingTime, value);
    }

    /// <summary>Gets or sets the document security flags (<c>DocSecurity</c>), as written, or <see langword="null"/> when absent.</summary>
    public int? DocSecurity
    {
        get => _docSecurity;
        set => ModelProperty.Set(this, ref _docSecurity, value);
    }

    /// <summary>Gets or sets whether thumbnails are scaled rather than cropped (<c>ScaleCrop</c>), or <see langword="null"/> when absent.</summary>
    public bool? ScaleCrop
    {
        get => _scaleCrop;
        set => ModelProperty.Set(this, ref _scaleCrop, value);
    }

    /// <summary>Gets or sets whether the links of the presentation are up to date (<c>LinksUpToDate</c>), or <see langword="null"/> when absent.</summary>
    public bool? LinksUpToDate
    {
        get => _linksUpToDate;
        set => ModelProperty.Set(this, ref _linksUpToDate, value);
    }

    /// <summary>Gets or sets whether the presentation is shared between producers (<c>SharedDoc</c>), or <see langword="null"/> when absent.</summary>
    public bool? SharedDoc
    {
        get => _sharedDoc;
        set => ModelProperty.Set(this, ref _sharedDoc, value);
    }

    /// <summary>Gets or sets whether hyperlinks were changed and need updating (<c>HyperlinksChanged</c>), or <see langword="null"/> when absent.</summary>
    public bool? HyperlinksChanged
    {
        get => _hyperlinksChanged;
        set => ModelProperty.Set(this, ref _hyperlinksChanged, value);
    }

    /// <summary>
    /// Gets or sets whether the part declares a digital signature (<c>DigSig</c>): <see langword="null"/> when the element is
    /// absent, <see langword="true"/> when it is present. The signature itself is not interpreted; the element is kept in
    /// <see cref="ModelNode.Preserved"/>.
    /// </summary>
    public bool? HasDigitalSignature
    {
        get => _hasDigitalSignature;
        set => ModelProperty.Set(this, ref _hasDigitalSignature, value);
    }

    /// <summary>
    /// Gets the groups of titles in <see cref="TitlesOfParts"/> (<c>HeadingPairs</c>), in file order. Empty when absent. Read-only
    /// (FR-DOM-182).
    /// </summary>
    public IReadOnlyList<HeadingPair> HeadingPairs => _headingPairs;

    /// <summary>Gets the titles of the parts of the presentation (<c>TitlesOfParts</c>), in file order. Empty when absent. Read-only (FR-DOM-182).</summary>
    public IReadOnlyList<string> TitlesOfParts => _titlesOfParts;

    /// <summary>Gets the number of slides (<c>Slides</c>), or <see langword="null"/> when absent. Read-only (FR-DOM-182).</summary>
    public int? Slides
    {
        get => _slides;
        internal set => ModelProperty.Set(this, ref _slides, value);
    }

    /// <summary>Gets the number of hidden slides (<c>HiddenSlides</c>), or <see langword="null"/> when absent. Read-only (FR-DOM-182).</summary>
    public int? HiddenSlides
    {
        get => _hiddenSlides;
        internal set => ModelProperty.Set(this, ref _hiddenSlides, value);
    }

    /// <summary>Gets the number of slides with notes (<c>Notes</c>), or <see langword="null"/> when absent. Read-only (FR-DOM-182).</summary>
    public int? Notes
    {
        get => _notes;
        internal set => ModelProperty.Set(this, ref _notes, value);
    }

    /// <summary>Gets the number of paragraphs (<c>Paragraphs</c>), or <see langword="null"/> when absent. Read-only (FR-DOM-182).</summary>
    public int? Paragraphs
    {
        get => _paragraphs;
        internal set => ModelProperty.Set(this, ref _paragraphs, value);
    }

    /// <summary>Gets the number of words (<c>Words</c>), or <see langword="null"/> when absent. Read-only (FR-DOM-182).</summary>
    public int? Words
    {
        get => _words;
        internal set => ModelProperty.Set(this, ref _words, value);
    }

    /// <summary>Gets the number of characters without spaces (<c>Characters</c>), or <see langword="null"/> when absent. Read-only (FR-DOM-182).</summary>
    public int? Characters
    {
        get => _characters;
        internal set => ModelProperty.Set(this, ref _characters, value);
    }

    /// <summary>Gets the number of characters with spaces (<c>CharactersWithSpaces</c>), or <see langword="null"/> when absent. Read-only (FR-DOM-182).</summary>
    public int? CharactersWithSpaces
    {
        get => _charactersWithSpaces;
        internal set => ModelProperty.Set(this, ref _charactersWithSpaces, value);
    }

    /// <summary>Gets the number of lines (<c>Lines</c>), or <see langword="null"/> when absent. Read-only (FR-DOM-182).</summary>
    public int? Lines
    {
        get => _lines;
        internal set => ModelProperty.Set(this, ref _lines, value);
    }

    /// <summary>Gets the number of audio and video clips (<c>MMClips</c>), or <see langword="null"/> when absent. Read-only (FR-DOM-182).</summary>
    public int? MultimediaClips
    {
        get => _multimediaClips;
        internal set => ModelProperty.Set(this, ref _multimediaClips, value);
    }

    /// <summary>Gets the number of pages (<c>Pages</c>), or <see langword="null"/> when absent. Read-only (FR-DOM-182).</summary>
    public int? Pages
    {
        get => _pages;
        internal set => ModelProperty.Set(this, ref _pages, value);
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "extended properties";

    /// <summary>
    /// Replaces the heading pairs, as the reader and the statistics of a save do. Records one mutation when the pairs differ.
    /// </summary>
    /// <param name="pairs">The pairs, in order. May be empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pairs"/> is <see langword="null"/>, or a pair has no name. Nothing changes.</exception>
    internal void SetHeadingPairs(IEnumerable<HeadingPair> pairs)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        HeadingPair[] copy = [.. pairs];
        foreach (HeadingPair pair in copy)
        {
            ArgumentNullException.ThrowIfNull(pair.Name, nameof(pairs));
        }

        if (_headingPairs.SequenceEqual(copy))
        {
            return;
        }

        ModelProperty.WillSet(this, ref _headingPairs);
        _headingPairs = copy.Length == 0 ? s_noHeadingPairs : Array.AsReadOnly(copy);
        OnChanged(ChangeKind.Property);
    }

    /// <summary>
    /// Replaces the titles of parts, as the reader and the statistics of a save do. Records one mutation when the titles differ.
    /// </summary>
    /// <param name="titles">The titles, in order. May be empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="titles"/> is <see langword="null"/>, or a title is. Nothing changes.</exception>
    internal void SetTitlesOfParts(IEnumerable<string> titles)
    {
        ArgumentNullException.ThrowIfNull(titles);
        string[] copy = [.. titles];
        foreach (string title in copy)
        {
            ArgumentNullException.ThrowIfNull(title, nameof(titles));
        }

        if (_titlesOfParts.SequenceEqual(copy, StringComparer.Ordinal))
        {
            return;
        }

        ModelProperty.WillSet(this, ref _titlesOfParts);
        _titlesOfParts = copy.Length == 0 ? s_noTitles : Array.AsReadOnly(copy);
        OnChanged(ChangeKind.Property);
    }

    /// <summary>
    /// Resets every property except the statistics to absent without recording a mutation, so that
    /// <see cref="DocumentProperties.ClearBuiltIn"/> records one for the whole call (FR-DOM-187). The heading pairs and the titles
    /// of parts are not statistics: they become empty. Preserved content stays.
    /// </summary>
    /// <returns><see langword="true"/> when a property held a value.</returns>
    internal bool ResetBuiltIn()
    {
        bool changed = false;
        changed |= DocumentProperties.Reset(ref _application);
        changed |= DocumentProperties.Reset(ref _appVersion);
        changed |= DocumentProperties.Reset(ref _company);
        changed |= DocumentProperties.Reset(ref _manager);
        changed |= DocumentProperties.Reset(ref _template);
        changed |= DocumentProperties.Reset(ref _presentationFormat);
        changed |= DocumentProperties.Reset(ref _hyperlinkBase);
        changed |= DocumentProperties.Reset(ref _totalEditingTime);
        changed |= DocumentProperties.Reset(ref _docSecurity);
        changed |= DocumentProperties.Reset(ref _scaleCrop);
        changed |= DocumentProperties.Reset(ref _linksUpToDate);
        changed |= DocumentProperties.Reset(ref _sharedDoc);
        changed |= DocumentProperties.Reset(ref _hyperlinksChanged);
        changed |= DocumentProperties.Reset(ref _hasDigitalSignature);
        if (_headingPairs.Count > 0)
        {
            _headingPairs = s_noHeadingPairs;
            changed = true;
        }

        if (_titlesOfParts.Count > 0)
        {
            _titlesOfParts = s_noTitles;
            changed = true;
        }

        return changed;
    }

    /// <summary>Creates a detached copy that declares the same values and keeps the same preserved content.</summary>
    /// <returns>The copy.</returns>
    internal ExtendedProperties Clone()
    {
        var copy = new ExtendedProperties
        {
            _application = _application,
            _appVersion = _appVersion,
            _company = _company,
            _manager = _manager,
            _template = _template,
            _presentationFormat = _presentationFormat,
            _hyperlinkBase = _hyperlinkBase,
            _totalEditingTime = _totalEditingTime,
            _docSecurity = _docSecurity,
            _scaleCrop = _scaleCrop,
            _linksUpToDate = _linksUpToDate,
            _sharedDoc = _sharedDoc,
            _hyperlinksChanged = _hyperlinksChanged,
            _hasDigitalSignature = _hasDigitalSignature,
            _headingPairs = _headingPairs.Count == 0 ? s_noHeadingPairs : Array.AsReadOnly(_headingPairs.ToArray()),
            _titlesOfParts = _titlesOfParts.Count == 0 ? s_noTitles : Array.AsReadOnly(_titlesOfParts.ToArray()),
            _slides = _slides,
            _hiddenSlides = _hiddenSlides,
            _notes = _notes,
            _paragraphs = _paragraphs,
            _words = _words,
            _characters = _characters,
            _charactersWithSpaces = _charactersWithSpaces,
            _lines = _lines,
            _multimediaClips = _multimediaClips,
            _pages = _pages,
        };
        DocumentProperties.CopyPreserved(this, copy);
        return copy;
    }
}
