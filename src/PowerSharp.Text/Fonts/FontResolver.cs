// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Diagnostics;

namespace PowerSharp.Text.Fonts;

/// <summary>The answer of <see cref="FontResolver"/>: the face for a typeface request and what was changed on the way (chapter 12 section 6.4.1).</summary>
/// <param name="Face">The face to use, or <see langword="null"/> when no family of the provider fits, not even the default of the slot.</param>
/// <param name="Request">The request that was answered.</param>
/// <param name="SyntheticBold">Whether the caller has to embolden the face because the run is bold and the face is not.</param>
/// <param name="SyntheticItalic">Whether the caller has to slant the face because the run is italic and the face is upright.</param>
/// <param name="Substitutions">The changes, in the order of FR-LYT-073: the substitution of the family, if any, then the synthesized style; empty when the face is the one that the request names.</param>
internal sealed record ResolvedTypeface(
    FontFace? Face,
    FontRequest Request,
    bool SyntheticBold,
    bool SyntheticItalic,
    IReadOnlyList<FontSubstitutionInfo> Substitutions)
{
    /// <summary>Gets a value indicating whether a face was found.</summary>
    public bool IsResolved => Face is not null;
}

/// <summary>
/// Turns the typeface of a run into a face of a provider (chapter 12 section 6.4.1 steps 3 to 7 and 9, FR-LYT-065, FR-LYT-066,
/// FR-LYT-073, FR-LYT-074): caller rules, the lookup, the caller rules and the built-in table for a missing family, and the default font
/// of the slot, in this order; every change is recorded with its reason.
/// </summary>
/// <remarks>
/// <para>
/// <b>Steps.</b> An empty typeface becomes the default font of the slot (<c>DefaultRegularFont</c> for the Latin and the
/// complex-script slot, <c>DefaultEastAsianFont</c>, <c>DefaultSymbolFont</c>). The first caller rule with the condition
/// <see cref="FontSubstitutionCondition.Always"/> whose source is the typeface replaces it, whether the family is installed or not; a
/// rule applies once, so a chain of rules is not followed. The provider is asked for the family. When it has none, the rules with
/// <see cref="FontSubstitutionCondition.WhenMissing"/> are tried in order (first the ones whose source is the typeface and whose
/// target the provider has), then the rows of the built-in table when the options allow it (<see cref="BuiltInSubstitutions"/>), then
/// the default font of the slot, which is looked up like any other family (its own <c>WhenMissing</c> rules and built-in row apply, so
/// that a missing Calibri still gives Carlito). A leading <c>@</c> (vertical text) does not take part in the comparison with the rules
/// and stays on the family that replaces the typeface. Rule sources and families match ignoring case and surrounding spaces.
/// </para>
/// <para>
/// <b>Reasons.</b> A typeface that the run did not name is recorded as <see cref="SubstitutionReason.Default"/> (unless an
/// <c>Always</c> rule replaced the default). Otherwise the reason is the last step that changed the family. No face at all is
/// <see cref="SubstitutionReason.Missing"/>; a face that lacks the requested bold or italic adds
/// <see cref="SubstitutionReason.SyntheticStyle"/>. <see cref="SubstitutionReason.Fallback"/> belongs to the per-cluster fallback,
/// <see cref="SubstitutionReason.Embedded"/> to the document font service; this class never gives them.
/// </para>
/// <para>
/// <b>Caching.</b> Results are cached per (typeface as written, bold, italic, slot, script, language, <see cref="IFontProvider.Version"/>),
/// so a provider that changed (a new version) never gets an answer from before, and two providers never share an answer. A cache hit
/// returns the same instance. The cache holds at most <see cref="MaxCachedResults"/> results and is emptied when it is full. When a
/// reporter was given, a result that is cached for the first time reports PS1203 for each substitution and PS1207 for a synthesized style.
/// </para>
/// <para>
/// The rules, the built-in switch and the defaults come from <see cref="FontProvider"/> itself when the provider is one; the options
/// given to the constructor serve every other provider. The resolver is thread-safe.
/// </para>
/// </remarks>
internal sealed class FontResolver
{
    /// <summary>The most results that the cache keeps before it is emptied.</summary>
    internal const int MaxCachedResults = 4096;

    private const char VerticalPrefix = '@';

    private readonly FontOptions _options;
    private readonly DiagnosticsReporter? _reporter;
    private readonly ConcurrentDictionary<CacheKey, ResolvedTypeface> _cache = new();

    /// <summary>Initializes a resolver.</summary>
    /// <param name="options">The rules and defaults for providers that are not a <see cref="FontProvider"/>; <see langword="null"/> is <see cref="FontOptions.Default"/>.</param>
    /// <param name="reporter">The reporter that receives PS1203 and PS1207, or <see langword="null"/> for none.</param>
    internal FontResolver(FontOptions? options = null, DiagnosticsReporter? reporter = null)
    {
        _options = options ?? FontOptions.Default;
        _reporter = reporter;
    }

    /// <summary>Gets the number of results in the cache.</summary>
    internal int CachedCount => _cache.Count;

    /// <summary>Empties the cache.</summary>
    internal void ClearCache()
    {
        _cache.Clear();
    }

    /// <summary>Resolves a typeface request to a face of a provider.</summary>
    /// <param name="provider">The provider that has the faces.</param>
    /// <param name="request">The request; an empty family asks for the default font of the slot.</param>
    /// <returns>The face, the style to synthesize and the substitutions; cached per request and provider version.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="provider"/> is <see langword="null"/>.</exception>
    internal ResolvedTypeface Resolve(IFontProvider provider, in FontRequest request)
    {
        ArgumentNullException.ThrowIfNull(provider);
        var key = new CacheKey(provider.Version, request.Family ?? string.Empty, request.Bold, request.Italic, request.Slot, request.Script, request.Language);
        if (_cache.TryGetValue(key, out ResolvedTypeface? cached))
        {
            return cached;
        }

        FontOptions options = provider is FontProvider concrete ? concrete.Options : _options;
        ResolvedTypeface result = ComputeObserved(provider, options, request);
        if (_cache.Count >= MaxCachedResults)
        {
            _cache.Clear();
        }

        if (!_cache.TryAdd(key, result))
        {
            return _cache.TryGetValue(key, out ResolvedTypeface? winner) ? winner : result;
        }

        Report(result);
        return result;
    }

    // Only a request that is not in the cache gets a span. The family is not on it: the name comes from the document (NFR-NFR-272).
    private static ResolvedTypeface ComputeObserved(IFontProvider provider, FontOptions options, in FontRequest request)
    {
        long timer = PowerSharpTelemetry.StartOperationTimer();
        using Activity? activity = PowerSharpTelemetry.StartFontResolution();
        try
        {
            ResolvedTypeface result = Compute(provider, options, request);
            PowerSharpTelemetry.RecordOperationDuration(PowerSharpTelemetry.SpanNames.FontResolution, timer);
            return result;
        }
        catch (Exception exception)
        {
            PowerSharpTelemetry.RecordFailure(activity, exception);
            throw;
        }
    }

    private static ResolvedTypeface Compute(IFontProvider provider, FontOptions options, in FontRequest request)
    {
        string typeface = (request.Family ?? string.Empty).Trim();
        string name = StripVerticalPrefix(typeface, out bool vertical);
        string defaultFamily = DefaultFamily(options, request.Slot);
        SubstitutionReason? reason = null;
        string current = name;
        if (current.Length == 0)
        {
            current = defaultFamily;
            reason = SubstitutionReason.Default;
        }

        if (FindRule(options, FontSubstitutionCondition.Always, current) is { } always)
        {
            current = StripVerticalPrefix(always.TargetFamily.Trim(), out bool targetVertical);
            vertical |= targetVertical;
            reason = SubstitutionReason.RuleAlways;
        }

        FontResolution found = Lookup(provider, request, current, vertical);
        if (!found.IsResolved)
        {
            if (TryReplace(provider, options, request, current, vertical, out FontResolution replacement, out SubstitutionReason replaced))
            {
                found = replacement;
                reason = reason == SubstitutionReason.Default ? reason : replaced;
            }
            else if (!string.Equals(current, defaultFamily, StringComparison.OrdinalIgnoreCase))
            {
                FontResolution fallback = Lookup(provider, request, defaultFamily, vertical);
                if (fallback.IsResolved || TryReplace(provider, options, request, defaultFamily, vertical, out fallback, out _))
                {
                    found = fallback;
                    reason = SubstitutionReason.Default;
                }
            }
        }

        return Describe(found, request, typeface, reason);
    }

    private static ResolvedTypeface Describe(FontResolution found, in FontRequest request, string typeface, SubstitutionReason? reason)
    {
        List<FontSubstitutionInfo> substitutions = [];
        if (found.Face is not { } face)
        {
            substitutions.Add(new FontSubstitutionInfo(typeface, request.Slot, string.Empty, null, SubstitutionReason.Missing));
            return new ResolvedTypeface(null, request, SyntheticBold: false, SyntheticItalic: false, substitutions.AsReadOnly());
        }

        if (reason is { } changed)
        {
            substitutions.Add(new FontSubstitutionInfo(typeface, request.Slot, face.FamilyName, face.Id, changed));
        }

        if (found.SyntheticBold || found.SyntheticItalic)
        {
            substitutions.Add(new FontSubstitutionInfo(typeface, request.Slot, face.FamilyName, face.Id, SubstitutionReason.SyntheticStyle));
        }

        return new ResolvedTypeface(face, request, found.SyntheticBold, found.SyntheticItalic, substitutions.AsReadOnly());
    }

    private static bool TryReplace(
        IFontProvider provider,
        FontOptions options,
        in FontRequest request,
        string name,
        bool vertical,
        out FontResolution replacement,
        out SubstitutionReason reason)
    {
        foreach (FontSubstitutionRule rule in options.SubstitutionRules)
        {
            if (rule.Condition == FontSubstitutionCondition.WhenMissing && SameFamily(rule.SourceFamily, name))
            {
                string target = StripVerticalPrefix(rule.TargetFamily.Trim(), out bool targetVertical);
                replacement = Lookup(provider, request, target, vertical || targetVertical);
                if (replacement.IsResolved)
                {
                    reason = SubstitutionReason.RuleWhenMissing;
                    return true;
                }
            }
        }

        if (options.UseBuiltInSubstitutions)
        {
            foreach (string substitute in BuiltInSubstitutions.GetSubstitutes(name))
            {
                replacement = Lookup(provider, request, substitute, vertical);
                if (replacement.IsResolved)
                {
                    reason = SubstitutionReason.BuiltIn;
                    return true;
                }
            }
        }

        replacement = new FontResolution(null, request);
        reason = SubstitutionReason.Missing;
        return false;
    }

    private static FontSubstitutionRule? FindRule(FontOptions options, FontSubstitutionCondition condition, string name)
    {
        foreach (FontSubstitutionRule rule in options.SubstitutionRules)
        {
            if (rule.Condition == condition && SameFamily(rule.SourceFamily, name))
            {
                return rule;
            }
        }

        return null;
    }

    private static bool SameFamily(string ruleSource, string name)
    {
        return string.Equals(StripVerticalPrefix(ruleSource.Trim(), out _), name, StringComparison.OrdinalIgnoreCase);
    }

    private static FontResolution Lookup(IFontProvider provider, in FontRequest request, string name, bool vertical)
    {
        string family = vertical ? VerticalPrefix + name : name;
        return provider.Resolve(new FontRequest(family, request.Bold, request.Italic, request.Slot, request.Script, request.Language));
    }

    private static string StripVerticalPrefix(string typeface, out bool vertical)
    {
        if (typeface.Length > 1 && typeface[0] == VerticalPrefix)
        {
            string family = typeface[1..].Trim();
            if (family.Length > 0)
            {
                vertical = true;
                return family;
            }
        }

        vertical = false;
        return typeface;
    }

    private static string DefaultFamily(FontOptions options, FontSlot slot)
    {
        return slot switch
        {
            FontSlot.EastAsian => options.DefaultEastAsianFont,
            FontSlot.Symbol => options.DefaultSymbolFont,
            _ => options.DefaultRegularFont,
        };
    }

    private void Report(ResolvedTypeface result)
    {
        DiagnosticsReporter? reporter = _reporter;
        if (reporter is null)
        {
            return;
        }

        foreach (FontSubstitutionInfo info in result.Substitutions)
        {
            DiagnosticDescriptor descriptor = info.Reason == SubstitutionReason.SyntheticStyle
                ? DiagnosticDescriptors.SyntheticBoldOrItalicUsed
                : DiagnosticDescriptors.FontSubstituted;
            if (!reporter.IsEnabled(descriptor))
            {
                continue;
            }

            string requested = MessageText.Sanitize(info.RequestedTypeface);
            reporter.Report(
                descriptor,
                arguments:
                [
                    new("requested", requested),
                    new("used", MessageText.Sanitize(info.UsedFamily)),
                    new("reason", info.Reason.ToString()),
                    new("slot", info.Slot.ToString()),
                ],
                deduplicationKey: string.Concat("Font.Substitution@", info.Reason.ToString(), "@", info.Slot.ToString(), "@", requested));
        }
    }

    private readonly record struct CacheKey(long Version, string Family, bool Bold, bool Italic, FontSlot Slot, UnicodeScript? Script, string? Language);
}
