// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.SmartArt;

namespace PowerSharp.Themes;

/// <summary>
/// The fonts of one role of a <see cref="FontScheme"/> (<c>a:majorFont</c> or <c>a:minorFont</c>, ECMA-376 part 1 section 20.1.4.1.24
/// and 20.1.4.1.25, spec 08 sections 3.3 and 4.3, FR-THM-040 to FR-THM-042, INV-THM-2): the Latin, East Asian and complex-script
/// fonts and the ordered list of fonts for single scripts.
/// </summary>
/// <remarks>
/// <para>
/// The three fonts are always present; a typeface may be empty. Setting a <see cref="ThemeFont"/> whose typeface is
/// <see langword="null"/> stores an empty typeface.
/// </para>
/// <para>
/// <see cref="Scripts"/> keeps the order of the file. A script is looked up by its ISO 15924 code compared ignoring case, and a
/// replaced script keeps its place and the spelling it was first written with. A code that is not four letters is accepted and kept
/// (FR-THM-042); setting one on a collection that belongs to a presentation reports <c>PS0808</c>, and so does a reader of a file.
/// A file may list one script twice; the reader keeps both entries so that nothing is lost, the lookups answer with the first, and the
/// next <see cref="SetScriptFont"/> or <see cref="RemoveScriptFont"/> of that script leaves at most one.
/// </para>
/// <para>
/// The number of script fonts is limited by <c>MaxScriptFontsPerCollection</c> (512 unless the reader of a file was given another
/// limit); adding one beyond it throws <see cref="ResourceLimitExceededException"/>.
/// </para>
/// </remarks>
#pragma warning disable CA1711 // The name is the one of spec 08 section 3.3 and IR-THM-001; the type is the font collection of a theme (a:majorFont, a:minorFont), not a .NET collection.
public sealed class ThemeFontCollection : ModelNode
#pragma warning restore CA1711
{
    private static readonly long s_defaultMaxScripts = new ResourceLimits().MaxScriptFontsPerCollection;

    private readonly List<ScriptFont> _scripts = [];
    private readonly ReadOnlyCollection<ScriptFont> _scriptsView;
    private ThemeFont _latin;
    private ThemeFont _eastAsian = ThemeFont.Empty;
    private ThemeFont _complexScript = ThemeFont.Empty;

    /// <summary>Initializes a collection with a Latin typeface, empty East Asian and complex-script fonts and no script fonts.</summary>
    /// <param name="latinTypeface">The typeface of the Latin font.</param>
    internal ThemeFontCollection(string latinTypeface)
    {
        ArgumentNullException.ThrowIfNull(latinTypeface);
        _latin = new ThemeFont(latinTypeface);
        _scriptsView = new ReadOnlyCollection<ScriptFont>(_scripts);
        MaxScriptFonts = s_defaultMaxScripts;
    }

    /// <summary>Gets or sets the font for Latin text (<c>a:latin</c>).</summary>
    public ThemeFont Latin
    {
        get => _latin;
        set => SetFont(ref _latin, value);
    }

    /// <summary>Gets or sets the font for East Asian text (<c>a:ea</c>); the typeface may be empty.</summary>
    public ThemeFont EastAsian
    {
        get => _eastAsian;
        set => SetFont(ref _eastAsian, value);
    }

    /// <summary>Gets or sets the font for complex-script text (<c>a:cs</c>); the typeface may be empty.</summary>
    public ThemeFont ComplexScript
    {
        get => _complexScript;
        set => SetFont(ref _complexScript, value);
    }

    /// <summary>Gets the script fonts in file order (<c>a:font@script@typeface</c>).</summary>
    public IReadOnlyList<ScriptFont> Scripts => _scriptsView;

    /// <summary>Gets or sets the most script fonts the collection may hold (<c>MaxScriptFontsPerCollection</c>); the readers set it from the limits of the load.</summary>
    internal long MaxScriptFonts { get; set; }

    /// <inheritdoc/>
    internal override string DiagnosticName => "a theme font collection";

    /// <summary>
    /// Sets the typeface for a script: replaces the typeface of the entry that has the code, compared ignoring case, keeping its
    /// place and its spelling, or appends a new entry. Setting the typeface that is already there changes nothing.
    /// </summary>
    /// <param name="script">The ISO 15924 code, for example <c>Jpan</c>. A code that is not four letters is kept and reported with <c>PS0808</c>.</param>
    /// <param name="typeface">The typeface; may be empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="script"/> or <paramref name="typeface"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A new entry would exceed <c>MaxScriptFontsPerCollection</c>. Nothing changes.</exception>
    public void SetScriptFont(string script, string typeface)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(typeface);
        int index = IndexOfScript(script);
        if (index < 0)
        {
            ThemeEdits.EnsureRoom(this, LimitIds.MaxScriptFontsPerCollection, MaxScriptFonts, _scripts.Count);
            if (!ScriptFont.IsValidCode(script))
            {
                Presentation?.EditDiagnostics?.Report(
                    DiagnosticDescriptors.ScriptCodeInvalid,
                    deduplicationKey: "scriptCodeInvalid:" + script);
            }

            ModelJournal.ListChanging(this, _scripts);
            _scripts.Add(new ScriptFont(script, typeface));
            OnChanged(ChangeKind.Property);
            ThemeEdits.Note(this);
            return;
        }

        ScriptFont existing = _scripts[index];
        bool duplicates = IndexOfScript(script, index + 1) >= 0;
        if (!duplicates && string.Equals(existing.Typeface, typeface, StringComparison.Ordinal))
        {
            return;
        }

        ModelJournal.ListChanging(this, _scripts);
        _scripts[index] = existing with { Typeface = typeface };
        RemoveFrom(script, index + 1);
        OnChanged(ChangeKind.Property);
        ThemeEdits.Note(this);
    }

    /// <summary>Removes the script font that has the code, compared ignoring case (and any later entry of the same script).</summary>
    /// <param name="script">The ISO 15924 code.</param>
    /// <returns><see langword="true"/> when an entry was removed; <see langword="false"/> when there is none for the script.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="script"/> is <see langword="null"/>.</exception>
    public bool RemoveScriptFont(string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        int index = IndexOfScript(script);
        if (index < 0)
        {
            return false;
        }

        ModelJournal.ListChanging(this, _scripts);
        _scripts.RemoveAt(index);
        RemoveFrom(script, index);
        OnChanged(ChangeKind.Property);
        ThemeEdits.Note(this);
        return true;
    }

    /// <summary>Gets the typeface for a script, looked up ignoring case.</summary>
    /// <param name="script">The ISO 15924 code.</param>
    /// <returns>The typeface of the first entry for the script (it may be empty), or <see langword="null"/> when there is none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="script"/> is <see langword="null"/>.</exception>
    public string? GetScriptFont(string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        int index = IndexOfScript(script);
        return index < 0 ? null : _scripts[index].Typeface;
    }

    /// <summary>
    /// Appends a script font as a reader of a file does while it builds the model: duplicates are kept in file order, the change is not
    /// recorded, and a code that is not four letters is reported with <c>PS0808</c> (FR-THM-042).
    /// </summary>
    /// <param name="script">The <c>script</c> attribute as read.</param>
    /// <param name="typeface">The <c>typeface</c> attribute as read.</param>
    /// <param name="reporter">The reporter of the load, or <see langword="null"/> to report nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="script"/> or <paramref name="typeface"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The collection already holds the most script fonts it may.</exception>
    internal void AddLoadedScriptFont(string script, string typeface, DiagnosticsReporter? reporter)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(typeface);
        ThemeEdits.EnsureRoom(this, LimitIds.MaxScriptFontsPerCollection, MaxScriptFonts, _scripts.Count, reporter);
        if (!ScriptFont.IsValidCode(script))
        {
            reporter?.Report(DiagnosticDescriptors.ScriptCodeInvalid, deduplicationKey: "scriptCodeInvalid:" + script);
        }

        _scripts.Add(new ScriptFont(script, typeface));
    }

    /// <summary>Removes every script font without recording a change, so that a reader can replace what a new collection holds.</summary>
    internal void ClearLoadedScriptFonts()
    {
        _scripts.Clear();
    }

    /// <summary>
    /// Creates a detached collection with the same fonts, script fonts and preserved content (FR-THM-002); the copy is independent
    /// of this collection.
    /// </summary>
    /// <returns>The copy, which has no owner.</returns>
    internal ThemeFontCollection Clone()
    {
        var copy = new ThemeFontCollection(_latin.Typeface)
        {
            _latin = _latin,
            _eastAsian = _eastAsian,
            _complexScript = _complexScript,
            MaxScriptFonts = MaxScriptFonts,
        };
        copy._scripts.AddRange(_scripts);
        ThemeCloning.CopyPreserved(this, copy);
        return copy;
    }

    // Every edit of the fonts comes here; a reader builds collections that belong to no page yet.
    internal override void BeforeChangeRecorded()
    {
        SmartArtThemeFonts.OnChanged(this);
    }

    private void SetFont(ref ThemeFont field, ThemeFont value)
    {
        if (value.Typeface is null)
        {
            value = value with { Typeface = string.Empty };
        }

        if (ModelProperty.Set(this, ref field, value))
        {
            ThemeEdits.Note(this);
        }
    }

    private int IndexOfScript(string script, int start = 0)
    {
        for (int i = start; i < _scripts.Count; i++)
        {
            if (string.Equals(_scripts[i].Script, script, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    // Removes every entry of the script from position start on, from the end so that the positions stay valid.
    private void RemoveFrom(string script, int start)
    {
        for (int i = _scripts.Count - 1; i >= start; i--)
        {
            if (string.Equals(_scripts[i].Script, script, StringComparison.OrdinalIgnoreCase))
            {
                _scripts.RemoveAt(i);
            }
        }
    }
}
