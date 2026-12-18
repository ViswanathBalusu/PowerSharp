// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// Describes a presentation as a <see cref="DeckView"/> (spec 38 section 5.1, FR-AIX-010, FR-AIX-111, FR-AIX-113): the entry point of
/// the describe pipeline.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Describe(Presentation, DescribeOptions?)"/> reads <see cref="Presentation.Version"/>, walks the deck through the registered
/// contributors (<see cref="DescribeOptions.Contributors"/>, by default <see cref="DeckViewContributors.Default"/>) at the requested detail
/// level, drops the child nodes that the scope, notes and hidden filters of the options leave out, and returns the view with the version
/// and its entity tag. Describing reads the model and never changes it, so it may run on several threads at once while nobody changes the
/// presentation (spec 01 section 8); the same model and options always give the same view.
/// </para>
/// <para>
/// The entity tag combines the identity of the presentation and its version (spec 38 section 6.4): sixteen lowercase hexadecimal digits,
/// a hyphen and the version in decimal, for example <c>3fa1c2d4e5f60718-42</c>. The digits are the first eight bytes of SHA-256 over
/// the ASCII text <c>PowerSharp/DeckView/identity</c> followed by the sixteen bytes of the presentation's ID seed in RFC 9562 network
/// order. The seed is chosen once, when the presentation is created or loaded (<c>CreateOptions.IdSeed</c>, <c>LoadOptions.IdSeed</c>, or
/// derived from the creation time or the loaded bytes), so the identity stays the same for the life of the presentation, does not
/// depend on the machine, and two presentations loaded from the same bytes share it. Agents pass <see cref="DeckView.Version"/> back as
/// <c>ifMatchVersion</c>; the entity tag lets a host or cache tell views of different presentations apart.
/// </para>
/// </remarks>
public static class Describer
{
    // The domain-separation prefix of the identity hash.
    private static ReadOnlySpan<byte> IdentityPrefix => "PowerSharp/DeckView/identity"u8;

    /// <summary>Describes a presentation at the detail level and with the filters of the options.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="DescribeOptions.Default"/>.</param>
    /// <returns>The view: the deck node, every node the filters keep with its ref, the version and the entity tag.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The detail level of the options is not a defined value.</exception>
    /// <exception cref="ArgumentException">The scope of the options contains <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A registered contributor misused its builder.</exception>
    public static DeckView Describe(this Presentation presentation, DescribeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        options ??= DescribeOptions.Default;
        DetailLevel detail = options.Detail;
        if (detail is < DetailLevel.Outline or > DetailLevel.Full)
        {
            throw new ArgumentOutOfRangeException(nameof(options), detail, "The detail level of the describe options is not a defined value.");
        }

        var filter = new DescribeFilter(presentation, options);
        long version = presentation.Version;
        DeckViewContributors contributors = options.Contributors ?? DeckViewContributors.Default;
        DeckViewNode deck = contributors.Describe(presentation, ElementRef.Deck, detail, RefResolver.Default, filter.Includes, options);
        return new DeckView(detail, isLayoutAvailable: false, deck, version, ETagOf(presentation, version));
    }

    /// <summary>Returns the entity tag of a presentation at a version (see the remarks of <see cref="Describer"/>).</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="version">The version.</param>
    /// <returns>The entity tag.</returns>
    internal static string ETagOf(Presentation presentation, long version)
    {
        Span<byte> input = stackalloc byte[IdentityPrefix.Length + 16];
        IdentityPrefix.CopyTo(input);
        _ = presentation.Ids.Seed.TryWriteBytes(input[IdentityPrefix.Length..], bigEndian: true, out _);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        _ = SHA256.HashData(input, hash);
        return Convert.ToHexStringLower(hash[..8]) + "-" + version.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The scope, notes and hidden filters of one describe call (FR-AIX-111).</summary>
    private sealed class DescribeFilter
    {
        private readonly DescribeOptions _options;
        private readonly ElementRef[]? _scope;

        // The IDs of the slides of the sections that the scope names; null when it names none.
        private readonly HashSet<uint>? _sectionSlides;

        internal DescribeFilter(Presentation presentation, DescribeOptions options)
        {
            _options = options;
            if (options.Scope is not { Count: > 0 } scope)
            {
                return;
            }

            _scope = new ElementRef[scope.Count];
            for (int i = 0; i < _scope.Length; i++)
            {
                ElementRef item = scope[i] ?? throw new ArgumentException("The scope of the describe options must not contain null.", nameof(options));
                _scope[i] = item.Range is null ? item : item.WithRange(null);
                if (item.Scope.Kind == RefScopeKind.Section && item.Steps.Count == 0)
                {
                    _sectionSlides ??= [];
                    AddSectionSlides(presentation, item.Scope.Id, _sectionSlides);
                }
            }
        }

        /// <summary>Tells whether a child node is described.</summary>
        /// <param name="node">The model node.</param>
        /// <param name="reference">Its canonical ref.</param>
        /// <returns><see langword="true"/> when every filter keeps the node.</returns>
        internal bool Includes(object node, ElementRef reference)
        {
            if (!_options.IncludeHidden && node is Slide { Hidden: true })
            {
                return false;
            }

            if (!_options.IncludeNotes && (node is NotesSlide || reference.Scope.Kind == RefScopeKind.Notes))
            {
                return false;
            }

            if (_scope is null)
            {
                return true;
            }

            foreach (ElementRef target in _scope)
            {
                if (IsWithin(reference, target) || IsWithin(target, reference) || InScopedSection(reference))
                {
                    return true;
                }
            }

            return false;
        }

        // Whether outer addresses inner or one of its ancestors: the deck holds everything, a slide holds its notes, and otherwise the
        // scopes are equal and the steps of outer are a prefix of those of inner.
        private static bool IsWithin(ElementRef inner, ElementRef outer)
        {
            IReadOnlyList<RefStep> outerSteps = outer.Steps;
            if (outer.Scope.Kind == RefScopeKind.Deck && outerSteps.Count == 0)
            {
                return true;
            }

            if (outer.Scope.Kind == RefScopeKind.Slide && outerSteps.Count == 0
                && inner.Scope.Kind == RefScopeKind.Notes && inner.Scope.Id == outer.Scope.Id)
            {
                return true;
            }

            IReadOnlyList<RefStep> innerSteps = inner.Steps;
            if (inner.Scope != outer.Scope || outerSteps.Count > innerSteps.Count)
            {
                return false;
            }

            for (int i = 0; i < outerSteps.Count; i++)
            {
                if (outerSteps[i] != innerSteps[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static void AddSectionSlides(Presentation presentation, uint refNumber, HashSet<uint> slides)
        {
            if (presentation.SectionsOrNull is not { } sections)
            {
                return;
            }

            foreach (Section section in sections)
            {
                if ((uint)section.RefNumber == refNumber)
                {
                    foreach (Slide slide in section.Slides)
                    {
                        _ = slides.Add(slide.Id);
                    }
                }
            }
        }

        // Whether the node is a slide of a section that the scope names, or lies inside such a slide or its notes.
        private bool InScopedSection(ElementRef reference)
        {
            return _sectionSlides is not null
                && reference.Scope.Kind is RefScopeKind.Slide or RefScopeKind.Notes
                && _sectionSlides.Contains(reference.Scope.Id);
        }
    }
}
