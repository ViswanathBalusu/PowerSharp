// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Export.Web.Html;

namespace PowerSharp.Export.Web;

/// <summary>The builder that a hook writes with (T30.08.02). It writes into the page and never closes an element that the hook did not open.</summary>
internal sealed class HtmlBuilder : IHtmlBuilder
{
    private static readonly HashSet<string> s_refused = new(StringComparer.Ordinal) { "script", "iframe", "object", "embed", "base", "form", "meta" };

    private readonly HtmlWriter _writer;
    private readonly HtmlExportSession _session;
    private readonly string? _reference;
    private readonly Stack<string> _open = [];
    private bool _isDone;

    /// <summary>Creates the builder of a call.</summary>
    /// <param name="writer">The page.</param>
    /// <param name="session">The export.</param>
    /// <param name="reference">The ref for diagnostics, or <see langword="null"/>.</param>
    public HtmlBuilder(HtmlWriter writer, HtmlExportSession session, string? reference)
    {
        _writer = writer;
        _session = session;
        _reference = reference;
    }

    public IHtmlBuilder StartElement(string name)
    {
        ThrowIfDone();
        ArgumentNullException.ThrowIfNull(name);
        if (s_refused.Contains(name))
        {
            throw new ArgumentException("This element is not written for hooks, because it could run something or change the page.", nameof(name));
        }

        _ = _writer.StartElement(name);
        _open.Push(name);
        return this;
    }

    public IHtmlBuilder Attribute(string name, string value)
    {
        ThrowIfDone();
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        if (_open.Count == 0)
        {
            throw new InvalidOperationException("The hook has no element open.");
        }

        switch (name)
        {
            case "style":
                WriteStyle(value);
                break;
            case "srcset" or "imagesrcset":
                WriteCandidates(name, value);
                break;
            case "href" or "xlink:href" or "src" or "poster" or "cite" or "action" or "formaction" or "data" or "background" or "ping" or "manifest" or "longdesc":
                if (UrlPolicy.Filter(value, UrlPolicy.UseOfAttribute(name), _session.Reporter, _reference) is { } url)
                {
                    _ = _writer.UrlAttribute(name, url);
                    Allow(name, url);
                }

                break;
            case "srcdoc":
                throw new ArgumentException("This attribute holds a document and is not written for hooks.", nameof(name));
            default:
                _ = _writer.Attribute(name, value);
                break;
        }

        return this;
    }

    public IHtmlBuilder Text(string text)
    {
        ThrowIfDone();
        ArgumentNullException.ThrowIfNull(text);
        _ = _writer.Text(text);
        return this;
    }

    public IHtmlBuilder EndElement()
    {
        ThrowIfDone();
        if (_open.Count == 0)
        {
            throw new InvalidOperationException("The hook has no element open.");
        }

        _ = _open.Pop();
        _ = _writer.EndElement();
        return this;
    }

    public IHtmlBuilder TrustedHtml(string html)
    {
        ThrowIfDone();
        ArgumentNullException.ThrowIfNull(html);
        _ = _writer.Raw(html);
        _session.TrustedHtmlFragments++;
        return this;
    }

    /// <summary>Ends the call: closes what is open (<c>PS3004</c>) and lets nothing more be written.</summary>
    public void Complete()
    {
        if (_open.Count > 0)
        {
            _session.Reporter.Report(DiagnosticDescriptors.HookLeftElementsOpen, elementRef: _reference);
        }

        while (_open.TryPop(out _))
        {
            _ = _writer.EndElement();
        }

        _isDone = true;
    }

    private void WriteStyle(string value)
    {
        if (CssCheck.IsSafe(value))
        {
            _session.WriteStyleAttribute(_writer, value);
        }
        else
        {
            _session.Reporter.Report(DiagnosticDescriptors.CustomCSSSanitized, elementRef: _reference);
        }
    }

    // A list of addresses with their descriptors. One bad address drops the list, and an address with a comma has to be written as %2C.
    private void WriteCandidates(string name, string value)
    {
        var addresses = new List<string>();
        foreach (string candidate in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string address = candidate.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries)[0];
            if (UrlPolicy.Filter(address, UrlUse.Resource, _session.Reporter, _reference) is null)
            {
                return;
            }

            addresses.Add(address);
        }

        _ = _writer.Attribute(name, value);
        addresses.ForEach(address => Allow(name, address));
    }

    // What the code of the caller loads is allowed in the policy of the page.
    private void Allow(string name, string url)
    {
        if (name is "poster" or "srcset" or "imagesrcset" or "background" || (name == "src" && _open.Peek() == "img"))
        {
            _session.Csp.AllowUrl(CspDirective.Image, url);
        }
        else if (name == "src" && _open.Peek() is "video" or "audio" or "source" or "track")
        {
            _session.Csp.AllowUrl(CspDirective.Media, url);
        }
    }

    private void ThrowIfDone()
    {
        if (_isDone)
        {
            throw new InvalidOperationException("The hook that this builder was made for has returned.");
        }
    }
}
