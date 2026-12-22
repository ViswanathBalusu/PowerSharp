// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Export.Web.Html;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Web;

/// <summary>
/// Decides for each resource whether a page carries it, refers to a file or does without it (T30.09.01, FR-WEB-110 to FR-WEB-113): the policy of the options is
/// asked once for a resource, and every address, also one that the caller gives, passes the URL policy and is allowed in the content security policy.
/// </summary>
internal sealed class ResourcePolicyEvaluator
{
    /// <summary>The largest resource that a page without files carries; media have their own limit.</summary>
    public const long MaxEmbeddedBytes = 64L * 1024 * 1024;

    private readonly HtmlExportOptions _options;
    private readonly WebResourceRegistry _registry;
    private readonly ContentSecurityPolicyBuilder _csp;
    private readonly Func<DiagnosticsReporter> _reporter;
    private readonly Dictionary<int, HtmlResourceDecision> _decisions = [];

    /// <summary>Creates the evaluator of an export.</summary>
    /// <param name="options">The options of the export.</param>
    /// <param name="registry">Its resources.</param>
    /// <param name="csp">Its content security policy.</param>
    /// <param name="reporter">Gets the reporter of the export.</param>
    public ResourcePolicyEvaluator(HtmlExportOptions options, WebResourceRegistry registry, ContentSecurityPolicyBuilder csp, Func<DiagnosticsReporter> reporter)
    {
        _options = options;
        _registry = registry;
        _csp = csp;
        _reporter = reporter;
    }

    /// <summary>Gets a value indicating whether the caller decides about resources.</summary>
    public bool HasPolicy => _options.ResourcePolicy is not null;

    /// <summary>Gets the decision about a resource. An address that the URL policy refuses makes it <see cref="HtmlResourceDecisionKind.Ignore"/>.</summary>
    /// <param name="resource">The resource.</param>
    /// <returns>The decision; <see cref="HtmlResourceDecision.Url"/> is only set for <see cref="HtmlResourceDecisionKind.Link"/>.</returns>
    /// <exception cref="InvalidOperationException">The policy returned an undefined kind.</exception>
    public HtmlResourceDecision Decide(WebResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        if (_options.ResourcePolicy is not { } policy)
        {
            return default;
        }

        if (!_decisions.TryGetValue(resource.Id, out HtmlResourceDecision decision))
        {
            decision = Check(policy(resource), resource);
            _decisions.Add(resource.Id, decision);
        }

        return decision;
    }

    /// <summary>Gets the address with which an element loads a resource, and writes its file when it needs one.</summary>
    /// <param name="resource">The resource, with its content.</param>
    /// <param name="embed">Whether the page carries it unless the policy says otherwise.</param>
    /// <param name="pagePath">The path of the page.</param>
    /// <param name="directive">The kind of the load.</param>
    /// <param name="ct">Cancels the writing of files.</param>
    /// <param name="limit">The largest size that a page without files carries.</param>
    /// <returns>The address, or <see langword="null"/> when the element is left out.</returns>
    /// <exception cref="WebExportException">The page has no files and the resource is too large to carry (<c>PS3010</c>).</exception>
    public string? Resolve(WebResource resource, bool embed, string pagePath, CspDirective directive, CancellationToken ct, long limit = MaxEmbeddedBytes)
    {
        HtmlResourceDecision decision = Decide(resource);
        switch (decision.Kind)
        {
            case HtmlResourceDecisionKind.Ignore:
                return null;
            case HtmlResourceDecisionKind.Link when decision.Url is { } given:
                _csp.AllowUrl(directive, given);
                return given;
            case HtmlResourceDecisionKind.Link:
                embed = false;
                break;
            case HtmlResourceDecisionKind.Embed:
                embed = true;
                break;
            default:
                break;
        }

        if (embed || !_registry.CanLink)
        {
            RequireEmbeddable(resource, _registry.GetLength(resource), limit);

            _csp.Allow(directive, CspSource.Data);
            return _registry.GetDataUri(resource);
        }

        if (GetFileUrl(resource, pagePath) is not { } url)
        {
            return null;
        }

        _ = _registry.EnsureWritten(resource, ct);
        _csp.AllowUrl(directive, url);
        return url;
    }

    /// <summary>Decides where a style sheet or a script goes.</summary>
    /// <returns>Whether it is written into the page, else its address, else that it is left out.</returns>
    public (bool IsInline, string? Url) ResolveText(WebResource resource, string pagePath, CspDirective directive, CancellationToken ct = default)
    {
        HtmlResourceDecision decision = Decide(resource);
        bool isInline = decision.Kind == HtmlResourceDecisionKind.Embed
            || (!_registry.CanLink && decision.Url is null && decision.Kind != HtmlResourceDecisionKind.Ignore);
        return isInline ? (true, null) : (false, Resolve(resource, embed: false, pagePath, directive, ct));
    }

    /// <summary>Ends an export to one stream that would hold something too large (<c>PS3010</c>).</summary>
    public void RequireEmbeddable(WebResource? resource, long length, long limit = MaxEmbeddedBytes)
    {
        if (!_registry.CanLink && length > limit)
        {
            WebExportException.Throw(_reporter(), DiagnosticDescriptors.ResourceTooLargeForSingleFile, "Export to files, or let the resource policy link or ignore it.", resource?.Source);
        }
    }

    /// <summary>Gets the address of a resource for a hyperlink, which no page can carry in itself.</summary>
    /// <returns>The address, or <see langword="null"/> when there is no file to go to.</returns>
    public string? ResolveLink(WebResource resource, string pagePath, CancellationToken ct)
    {
        HtmlResourceDecision decision = Decide(resource);
        if (decision.Kind == HtmlResourceDecisionKind.Ignore || (decision.Url is null && !_registry.CanLink))
        {
            return null;
        }

        string? url = decision.Url ?? GetFileUrl(resource, pagePath);
        if (UrlPolicy.Filter(url, UrlUse.Link, _reporter(), resource.Source?.ToString()) is not { } link)
        {
            return null;
        }

        if (decision.Url is null)
        {
            _ = _registry.EnsureWritten(resource, ct);
        }

        return link;
    }

    /// <summary>Gets the address of a file: that of <c>ResourceUrl</c>, that below the base of the media, or the relative one.</summary>
    /// <returns>The address, or <see langword="null"/> when the URL policy refuses it.</returns>
    public string? GetFileUrl(WebResource resource, string pagePath)
    {
        string url = _options.ResourceUrl is null && _options.Media.BaseUri is { } start && resource.Kind is WebResourceKind.Video or WebResourceKind.Audio
            ? start.TrimEnd('/') + "/" + WebResourceRegistry.RelativeUrl(string.Empty, resource.SuggestedPath)
            : _registry.GetUrl(resource, pagePath);
        return UrlPolicy.Filter(url, UrlUse.Resource, _reporter(), resource.Source?.ToString());
    }

    /// <summary>Writes an address of <see cref="Resolve"/> as an attribute.</summary>
    public static void WriteUrl(HtmlWriter writer, string attribute, string url)
    {
        // The data URLs are our own and long; they need no second look.
        _ = url.StartsWith("data:", StringComparison.Ordinal) ? writer.Attribute(attribute, url) : writer.UrlAttribute(attribute, url);
    }

    private HtmlResourceDecision Check(HtmlResourceDecision decision, WebResource resource)
    {
        if (!Enum.IsDefined(decision.Kind))
        {
            throw new InvalidOperationException("The resource policy returned an undefined kind of decision.");
        }

        if (decision is { Kind: HtmlResourceDecisionKind.Link, Url: not null })
        {
            string? url = UrlPolicy.Filter(decision.Url, UrlUse.Resource, _reporter(), resource.Source?.ToString());
            return url is null ? new HtmlResourceDecision(HtmlResourceDecisionKind.Ignore) : decision with { Url = url };
        }

        if (decision.Kind == HtmlResourceDecisionKind.Ignore)
        {
            _reporter().Report(DiagnosticDescriptors.ResourceWasIgnoredByResourcePolicy, elementRef: resource.Source?.ToString(), deduplicationKey: "PS3006 " + resource.Kind);
        }

        return decision with { Url = null };
    }
}
