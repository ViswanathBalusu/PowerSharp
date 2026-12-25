// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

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
    /// <summary>Describes a presentation at the detail level and with the filters of the options.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="DescribeOptions.Default"/>.</param>
    /// <returns>The view: the deck node, every node the filters keep with its ref, the version and the entity tag.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The detail level of the options is not a defined value.</exception>
    /// <exception cref="ArgumentException">The scope of the options contains <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A registered contributor misused its builder.</exception>
    /// <exception cref="FeatureNotSupportedException">The options ask for measured fields and no contributor measures (<c>PSA2401</c>).</exception>
    public static DeckView Describe(this Presentation presentation, DescribeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        options ??= DescribeOptions.Default;
        DetailLevel detail = options.Detail;
        if (detail is < DetailLevel.Outline or > DetailLevel.Full)
        {
            throw new ArgumentOutOfRangeException(nameof(options), detail, "The detail level of the describe options is not a defined value.");
        }

        DeckViewContributors contributors = options.Contributors ?? DeckViewContributors.Default;
        if (options.Measure && !contributors.Contributors.Any(static contributor => contributor.Measures))
        {
            throw new FeatureNotSupportedException(
                DiagnosticCode.Parse("PSA2401", CultureInfo.InvariantCulture),
                "A measuring request needs PowerSharp.Rendering, which is not available. Call Describe(options, measure: true) of that package.");
        }

        var filter = new DescribeFilter(presentation, options);
        long version = presentation.Version;
        DeckViewNode deck = contributors.Describe(presentation, ElementRef.Deck, detail, RefResolver.Default, filter.Includes, options);
        string etag = VersionGuard.ETagOf(presentation, version);
        if (options.MaxTokens is { } budget)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(budget, nameof(options));
            deck = BudgetedWriter.Fit(
                deck, budget, options.Tokens ?? HeuristicTokenEstimator.Default, options.OmissionOrder,
                tree => new DeckView(detail, isLayoutAvailable: options.Layout is not null, tree, version, etag).ToJson());
        }

        return new DeckView(detail, isLayoutAvailable: options.Layout is not null, deck, version, etag);
    }

    /// <summary>The scope, notes and hidden filters of one describe call (FR-AIX-111).</summary>
    private sealed class DescribeFilter
    {
        private readonly DescribeOptions _options;
        private readonly RefScopeSet? _scope;

        internal DescribeFilter(Presentation presentation, DescribeOptions options)
        {
            _options = options;
            if (options.Scope is not { Count: > 0 } scope)
            {
                return;
            }

            foreach (ElementRef? item in scope)
            {
                if (item is null)
                {
                    throw new ArgumentException("The scope of the describe options must not contain null.", nameof(options));
                }
            }

            _scope = new RefScopeSet(presentation, scope);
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

            return _scope is null || _scope.Touches(reference);
        }
    }
}
