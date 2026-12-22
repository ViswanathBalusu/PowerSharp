// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>Where the math font of a run comes from (chapter 19 FR-MTH-181).</summary>
internal enum MathFontSource
{
    /// <summary>The typeface of the run has a <c>MATH</c> table and is the math font.</summary>
    RunFont = 0,

    /// <summary>A font of <see cref="FontOptions.MathFallbackFonts"/> (or the built-in list) is the math font; PS1905 was reported.</summary>
    FallbackFont = 1,

    /// <summary>No font with a <c>MATH</c> table is available; the layout runs in the degraded mode of chapter 19 section 6.7.</summary>
    Degraded = 2,
}

/// <summary>The math font chosen for a run by <see cref="MathFontSelector"/>.</summary>
/// <param name="Source">Where the math font comes from.</param>
/// <param name="Math">The <c>MATH</c> data of the math font; <see langword="null"/> exactly when <paramref name="Source"/> is <see cref="MathFontSource.Degraded"/>.</param>
/// <param name="TextFace">The face of the run's own typeface, or <see langword="null"/> when the provider has none. In the degraded mode it is the face that the layout measures and draws with.</param>
internal sealed record MathFontSelection(MathFontSource Source, MathFontData? Math, FontFace? TextFace)
{
    /// <summary>Gets a value indicating whether the layout must use the degraded constants and synthesized glyphs (<see cref="Source"/> is <see cref="MathFontSource.Degraded"/>).</summary>
    public bool IsDegraded => Math is null;

    /// <summary>Gets what finds a face for a code point that neither font has, or <see langword="null"/>.</summary>
    public Func<int, FontFace?>? Fallback { get; init; }
}

/// <summary>
/// Chooses the font that a math run is laid out with (chapter 19 section 6.7, FR-MTH-181; T19.12.02): the run's effective typeface
/// when it has a <c>MATH</c> table; otherwise the first font of <see cref="FontOptions.MathFallbackFonts"/> (the built-in list
/// <see cref="BuiltInFallbackFonts"/> when the option is empty) that the provider has and that has a <c>MATH</c> table, reported as
/// PS1905; otherwise the degraded mode, which the caller handles (PS1906 is raised by the degraded layout, once per render).
/// </summary>
/// <remarks>
/// <para>
/// "Available" means that the provider resolves the family to a face <i>and</i> the face has a usable <c>MATH</c> table: a family that
/// the provider has without such a table (a text font that carries a math name) is skipped, because it cannot serve as a math font.
/// Fallback families are requested in the regular style of the Latin slot; the bold and italic of math text come from the
/// mathematical alphanumeric characters, not from the face style.
/// </para>
/// <para>
/// The outcome of the fallback search depends only on the provider (and its <see cref="IFontProvider.Version"/>), so the selector
/// remembers it for the last version it saw. PS1905 is reported with the requested family as de-duplication key, so a family is
/// reported once per reporter. The selector is thread-safe.
/// </para>
/// </remarks>
internal sealed class MathFontSelector
{
    private readonly IFontProvider _provider;
    private readonly IReadOnlyList<string> _fallbackFonts;
    private readonly DiagnosticsReporter? _reporter;
    private volatile FallbackSearch? _search;

    /// <summary>Initializes a selector.</summary>
    /// <param name="provider">The provider that has the faces.</param>
    /// <param name="options">The font options whose <see cref="FontOptions.MathFallbackFonts"/> is used; <see langword="null"/> is <see cref="FontOptions.Default"/>.</param>
    /// <param name="reporter">The reporter that receives PS1905, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="provider"/> is <see langword="null"/>.</exception>
    public MathFontSelector(IFontProvider provider, FontOptions? options = null, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _provider = provider;
        _reporter = reporter;
        IReadOnlyList<string> configured = (options ?? FontOptions.Default).MathFallbackFonts;
        _fallbackFonts = configured.Count > 0 ? configured : BuiltInFallbackFonts;
    }

    /// <summary>Gets the built-in list of fallback math fonts, in order (chapter 19 section 6.7).</summary>
    public static IReadOnlyList<string> BuiltInFallbackFonts { get; } = Array.AsReadOnly(
    [
        "Cambria Math",
        "STIX Two Math",
        "Latin Modern Math",
        "XITS Math",
        "Libertinus Math",
        "TeX Gyre Termes Math",
        "TeX Gyre Pagella Math",
        "Fira Math",
        "Noto Sans Math",
        "Asana Math",
    ]);

    /// <summary>Gets the families that the selector tries after the run's typeface, in order.</summary>
    public IReadOnlyList<string> FallbackFonts => _fallbackFonts;

    /// <summary>Chooses the math font of a run whose typeface is a request to the provider.</summary>
    /// <param name="request">The run's typeface request.</param>
    /// <returns>The selection.</returns>
    /// <exception cref="ArgumentException"><paramref name="request"/> names no family.</exception>
    public MathFontSelection Select(in FontRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Family))
        {
            throw new ArgumentException("The request names no family.", nameof(request));
        }

        return Select(_provider.Resolve(request).Face, request);
    }

    /// <summary>Chooses the math font of a run whose effective typeface the caller has already resolved (for example through the font resolution of the text layout).</summary>
    /// <param name="runFace">The face of the run's effective typeface, or <see langword="null"/> when none was found.</param>
    /// <param name="request">The typeface request of the run; its family names the run's typeface in PS1905.</param>
    /// <returns>The selection.</returns>
    public MathFontSelection Select(FontFace? runFace, in FontRequest request)
    {
        if (runFace is not null && MathFontData.Create(runFace) is { } own)
        {
            return new MathFontSelection(MathFontSource.RunFont, own, runFace);
        }

        if (FindFallback() is { } fallback)
        {
            ReportFallback(request.Family, fallback.Family);
            return new MathFontSelection(MathFontSource.FallbackFont, fallback.Data, runFace);
        }

        return new MathFontSelection(MathFontSource.Degraded, null, runFace);
    }

    private (string Family, MathFontData Data)? FindFallback()
    {
        long version = _provider.Version;
        FallbackSearch? known = _search;
        if (known is not null && known.Version == version)
        {
            return known.Found;
        }

        (string Family, MathFontData Data)? found = null;
        foreach (string family in _fallbackFonts)
        {
            FontResolution resolution = _provider.Resolve(new FontRequest(family));
            if (resolution.Face is { } face && MathFontData.Create(face) is { } data)
            {
                found = (family, data);
                break;
            }
        }

        _search = new FallbackSearch(version, found);
        return found;
    }

    private void ReportFallback(string requested, string used)
    {
        DiagnosticsReporter? reporter = _reporter;
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.RequestedMathFontNotFound;
        if (reporter is null || !reporter.IsEnabled(descriptor))
        {
            return;
        }

        string requestedText = MessageText.Sanitize(requested);
        reporter.Report(
            descriptor,
            arguments:
            [
                new KeyValuePair<string, string>("requested", requestedText),
                new KeyValuePair<string, string>("used", MessageText.Sanitize(used)),
            ],
            deduplicationKey: string.Concat("Math.Font@", requestedText.ToLowerInvariant()));
    }

    private sealed record FallbackSearch(long Version, (string Family, MathFontData Data)? Found);
}
