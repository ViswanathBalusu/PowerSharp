// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Export.Xps.Diagnostics;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Export.Xps.Navigation;

/// <summary>The names of the link targets of the pages and what the links of a page lead to (spec 28 section 6.7, FR-XPS-092, FR-XPS-095).</summary>
internal sealed class XpsLinkTargets
{
    private const string DocumentPrefix = "../FixedDocument.fdoc#";

    private readonly List<string[]> _names = [];
    private readonly Dictionary<int, string> _slides = [];
    private readonly DiagnosticsReporter _reporter;

    /// <summary>Names the pages of an export: each slide once, on the first page that shows it.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="pages">The pages.</param>
    /// <param name="slides">The zero-based indices of the exported slides, which handout pages show in order.</param>
    /// <param name="reporter">The reporter.</param>
    public XpsLinkTargets(Presentation presentation, IReadOnlyList<PageRef> pages, IReadOnlyList<int> slides, DiagnosticsReporter reporter)
    {
        _reporter = reporter;
        int handouts = pages.Count(static page => page.Kind == ScenePageKind.HandoutPage);
        int perPage = handouts == 0 ? 1 : (slides.Count + handouts - 1) / handouts;
        int handout = 0;
        foreach (PageRef page in pages)
        {
            IEnumerable<int> shown = page.Kind switch
            {
                ScenePageKind.HandoutPage => slides.Skip(handout++ * perPage).Take(perPage),
                ScenePageKind.Slide or ScenePageKind.NotesPage => [page.Index],
                _ => [],
            };
            var names = new List<string>();
            foreach (int index in shown)
            {
                if (!_slides.ContainsKey(index))
                {
                    string name = "Slide" + presentation.Slides[index].Id.ToString(CultureInfo.InvariantCulture);
                    _slides.Add(index, name);
                    names.Add(name);
                }
            }

            _names.Add([.. names]);
        }
    }

    /// <summary>Gets the names of a page: that of its root canvas first, then those of further slides.</summary>
    /// <param name="page">The zero-based index of the page.</param>
    /// <returns>The names, which may be none.</returns>
    public IReadOnlyList<string> GetNames(int page)
    {
        return _names[page];
    }

    /// <summary>Gets the target of a slide.</summary>
    /// <param name="slide">The zero-based index of the slide.</param>
    /// <returns>The URI of the target relative to a page or structure part, or <see langword="null"/> when the slide is not exported.</returns>
    public string? GetSlideUri(int slide)
    {
        return _slides.TryGetValue(slide, out string? name) ? DocumentPrefix + name : null;
    }

    /// <summary>Gets what a link leads to, reporting the links that cannot be written.</summary>
    /// <param name="target">The target of the link.</param>
    /// <param name="page">The zero-based index of the page of the link.</param>
    /// <returns>The <c>NavigateUri</c>, or <see langword="null"/>.</returns>
    public string? Resolve(LinkTarget target, int page)
    {
        switch (target.Kind)
        {
            case LinkTargetKind.Email:
                return LinkTargetMapper.ToMailto(target.EmailAddress!, target.EmailSubject);
            case LinkTargetKind.Uri:
                // FR-XPS-091: absolute URIs only.
                if (LinkTargetMapper.ToUri(target.Uri!) is { } uri && System.Uri.TryCreate(uri, System.UriKind.Absolute, out System.Uri? parsed) && uri.StartsWith(parsed.Scheme + ":", System.StringComparison.OrdinalIgnoreCase))
                {
                    return uri;
                }

                Report(DiagnosticDescriptors.LinkWithForbiddenSchemeDropped2, page);
                return null;
            default:
                int to = target.Kind == LinkTargetKind.Page
                    ? target.PageIndex!.Value
                    : target.Action switch
                    {
                        NamedAction.NextPage => page + 1,
                        NamedAction.PreviousPage => page - 1,
                        NamedAction.FirstPage => 0,
                        NamedAction.LastPage => _names.Count - 1,
                        _ => -1,
                    };
                if (to >= 0 && to < _names.Count && _names[to] is [string name, ..])
                {
                    return DocumentPrefix + name;
                }

                Report(DiagnosticDescriptors.LinkToEndShowAction, page);
                return null;
        }
    }

    /// <summary>Reports a link that could not be written, once per page.</summary>
    /// <param name="descriptor">PS2804 or PS2805.</param>
    /// <param name="page">The zero-based index of the page.</param>
    public void Report(DiagnosticDescriptor descriptor, int page)
    {
        if (_reporter.IsEnabled(descriptor))
        {
            _reporter.Report(descriptor, default, [], descriptor.Code.ToString() + "|" + page.ToString(CultureInfo.InvariantCulture));
        }
    }
}
