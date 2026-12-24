// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Xml;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>
/// Hands out the <c>Name</c> values of a FixedDocument (spec 28 FR-XPS-030, section 6.7): <c>Slide&lt;sldId&gt;</c> for the target of a slide and
/// <c>E&lt;n&gt;</c> for every other element, from 1 in the order of the requests. A name is a valid XML name without a colon and occurs once in
/// the document, so one instance serves the whole document and the names depend on the order of the requests only.
/// </summary>
/// <remarks>
/// A slide that is asked for again (a notes or handout page whose root canvas carries the name of the slide it shows, section 6.7, next to the
/// slide page itself) gets <c>Slide&lt;sldId&gt;_2</c>, <c>_3</c>, …, because a name cannot be used twice; the first request keeps the plain
/// name that the outline points at. The instance is not thread-safe.
/// </remarks>
internal sealed class XpsNameAllocator
{
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);

    private long _next = 1;

    /// <summary>Gets the number of names handed out or reserved so far.</summary>
    public int Count => _used.Count;

    /// <summary>Tells whether a text is an XML name without a colon (an <c>NCName</c>): the form every <c>Name</c> value has (FR-XPS-030).</summary>
    /// <param name="name">The text.</param>
    /// <returns><see langword="true"/> for a valid name; characters outside the Basic Multilingual Plane are not accepted.</returns>
    public static bool IsName(string? name)
    {
        if (string.IsNullOrEmpty(name) || !XmlConvert.IsStartNCNameChar(name[0]))
        {
            return false;
        }

        for (int index = 1; index < name.Length; index++)
        {
            if (!XmlConvert.IsNCNameChar(name[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets the name of the link target of a slide: <c>Slide&lt;sldId&gt;</c>, or with a suffix when that name was handed out already.</summary>
    /// <param name="slideId">The <c>sldId</c> of the slide.</param>
    /// <returns>For example <c>Slide256</c>, then <c>Slide256_2</c> for a second request.</returns>
    public string Slide(uint slideId)
    {
        string stem = "Slide" + slideId.ToString(CultureInfo.InvariantCulture);
        string name = stem;
        for (int attempt = 2; !_used.Add(name); attempt++)
        {
            name = stem + "_" + attempt.ToString(CultureInfo.InvariantCulture);
        }

        return name;
    }

    /// <summary>Gets the next name of an element that is not a slide target: <c>E1</c>, <c>E2</c>, ….</summary>
    /// <returns>The name.</returns>
    public string Next()
    {
        while (true)
        {
            string name = "E" + (_next++).ToString(CultureInfo.InvariantCulture);
            if (_used.Add(name))
            {
                return name;
            }
        }
    }

    /// <summary>Takes a name that the caller chose, so that none handed out later equals it.</summary>
    /// <param name="name">The name; a valid XML name without a colon.</param>
    /// <returns><see langword="true"/> when the name was free; <see langword="false"/> when it was taken already.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid XML name without a colon.</exception>
    public bool Reserve(string name)
    {
        if (!IsName(name))
        {
            throw new ArgumentException("A name is a valid XML name without a colon.", nameof(name));
        }

        return _used.Add(name);
    }
}

/// <summary>
/// Writes one FixedPage part (spec 28 FR-XPS-020, FR-XPS-030, FR-XPS-031, section 6.8): the page element with its size in XPS units and its
/// language, and the one root canvas that scales the markup in points to XPS units. The content of the page goes between
/// <see cref="Begin"/> and <see cref="Complete"/>, through <see cref="StartCanvas"/> and <see cref="Xml"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Page.</b> <c>Width</c> and <c>Height</c> come from <see cref="XpsNumberFormat.Units"/>, the same conversion that the
/// <c>PageContent</c> entry of the FixedDocument uses, so the two sizes are the same text. <c>xml:lang</c> is the language of the deck, or
/// <c>und</c> when there is none. The attributes are written in the order of the schema, <c>Width</c>, <c>Height</c>, <c>xml:lang</c>; the
/// optional <c>ContentBox</c>, <c>BleedBox</c> and <c>Name</c> are never written (their defaults are the page itself, and the link targets
/// are on the canvas, section 6.7).
/// </para>
/// <para>
/// <b>Root canvas.</b> The first and only child of the page is a <c>Canvas</c> whose <c>RenderTransform</c> is
/// <see cref="XpsNumberFormat.PointsToUnitsTransform"/>, so that everything inside is in points (section 3.2, rule 3). It carries the
/// <c>Name</c> of the page's link target when there is one.
/// </para>
/// <para>
/// <b>Canvases.</b> <see cref="StartCanvas"/> writes the attributes of a <c>Canvas</c> in schema order (<c>RenderTransform</c>, <c>Clip</c>,
/// <c>Opacity</c>, <c>Name</c>) and leaves out every one that has its default value: no transform or the identity, no clip, an opacity of 1,
/// no name. Numbers are written by <see cref="XpsNumberFormat"/>.
/// </para>
/// <para>
/// <b>Bytes.</b> UTF-8 without a byte order mark, no indentation, no comments. The XML declaration ends in a line feed (section 6.8);
/// the markup has no other line break, because attribute values are single-line numbers and names. The writer reads no clock, culture or
/// random source, so the same input gives the same bytes. The instance is not thread-safe, and it does not close the stream.
/// </para>
/// </remarks>
internal sealed class FixedPageWriter : IDisposable
{
    /// <summary>The language of a page whose deck has none: the BCP 47 tag for an undetermined language.</summary>
    public const string UndeterminedLanguage = "und";

    /// <summary>The namespace of the elements of a WPF page (FR-WEB-280).</summary>
    public const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    /// <summary>The namespace of <c>x:Key</c> in a WPF page.</summary>
    public const string XamlLanguageNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    private const int MaxSubtagLength = 8;

    private static readonly byte[] s_declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"u8.ToArray();

    private readonly XmlWriter _xml;

    private readonly string _namespace;

    private int _openCanvases;

    private bool _completed;

    private bool _fragment;

    private FixedPageWriter(XmlWriter xml, string ns)
    {
        _xml = xml;
        _namespace = ns;
    }

    /// <summary>Gets the writer of the page, for the elements between the canvases. Valid until <see cref="Complete"/> or <see cref="Dispose"/>.</summary>
    public XmlWriter Xml => _xml;

    /// <summary>Gets the namespace of the markup, which the variant decides; every element of the page is in it.</summary>
    public string Namespace => _namespace;

    /// <summary>Gets the number of canvases that are open, the root canvas included while the page is not complete.</summary>
    public int OpenCanvases => _openCanvases;

    /// <summary>
    /// Normalizes the language of a page: <see langword="null"/>, empty or white space gives <see cref="UndeterminedLanguage"/>; a well-formed
    /// BCP 47 tag is returned as it was given.
    /// </summary>
    /// <param name="language">The language of the deck, for example <c>en-US</c>, or <see langword="null"/>.</param>
    /// <returns>The value of <c>xml:lang</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="language"/> is not a well-formed language tag.</exception>
    public static string NormalizeLanguage(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return UndeterminedLanguage;
        }

        if (!IsLanguageTag(language))
        {
            throw new ArgumentException("The language '" + language + "' is not a well-formed language tag.", nameof(language));
        }

        return language;
    }

    /// <summary>
    /// Starts a FixedPage part: writes the declaration, the page element and the root canvas. The writer then stands inside the root canvas.
    /// </summary>
    /// <param name="variant">The variant, which decides the namespace of the markup.</param>
    /// <param name="widthPoints">The width of the page in points, finite and above zero (<see cref="XpsNumberFormat.Units"/>).</param>
    /// <param name="heightPoints">The height of the page in points, finite and above zero.</param>
    /// <param name="language">The language of the deck, or <see langword="null"/> for <see cref="UndeterminedLanguage"/>.</param>
    /// <param name="rootName">The <c>Name</c> of the root canvas, which makes it a link target, or <see langword="null"/> for none; a valid XML name without a colon.</param>
    /// <param name="output">The stream that receives the part, for example from <c>XpsPackageWriter.BeginPage</c>; the writer does not close it.</param>
    /// <param name="resources">
    /// Writes the <c>FixedPage.Resources</c> property element of the page (FR-XPS-047, <see cref="XpsPageBrushResources.Write"/>), which the schema puts before the root canvas; it is called with the XML writer and the namespace of
    /// the markup, after the attributes of the page and before the root canvas. <see langword="null"/> for a page with no resources.
    /// </param>
    /// <returns>The writer, inside the root canvas.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="variant"/> is not a defined variant.</exception>
    /// <exception cref="ArgumentException">
    /// A size is not finite, not above zero or above 1e9 points; <paramref name="language"/> or <paramref name="rootName"/> is not well-formed;
    /// or <paramref name="output"/> cannot be written. Everything is checked before the first byte goes out.
    /// </exception>
    public static FixedPageWriter Begin(
        XpsVariant variant,
        double widthPoints,
        double heightPoints,
        string? language,
        string? rootName,
        Stream output,
        Action<XmlWriter, string>? resources = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        string ns = XpsRelationships.TypeBase(variant);
        string width = XpsNumberFormat.Units(widthPoints);
        string height = XpsNumberFormat.Units(heightPoints);
        string lang = NormalizeLanguage(language);
        if (rootName is not null && !XpsNameAllocator.IsName(rootName))
        {
            throw new ArgumentException("The root canvas name '" + rootName + "' is not a valid XML name without a colon.", nameof(rootName));
        }

        // The declaration is written here, with a line feed (section 6.8); the shared writer would end it with CRLF.
        XmlWriter xml = SafeXml.CreateWriter(output, new SafeXmlWriterOptions(WriteDeclaration: false));
        output.Write(s_declaration);
        var page = new FixedPageWriter(xml, ns);
        xml.WriteStartElement("FixedPage", ns);
        // Declared first, so that the namespace leads the attributes; the framework writer would put it after the last one.
        xml.WriteAttributeString("xmlns", ns);
        xml.WriteAttributeString("Width", width);
        xml.WriteAttributeString("Height", height);
        xml.WriteAttributeString("xml", "lang", null, lang);
        resources?.Invoke(xml, ns);
        page.StartCanvasCore(XpsNumberFormat.PointsToUnitsTransform, clip: null, opacity: null, rootName);
        return page;
    }

    /// <summary>
    /// Starts a page for WPF instead of a FixedPage part (FR-WEB-280): a <c>Canvas</c> with the size of the page, which clips what is outside, and in it the canvas that scales the markup. The two take the places of the
    /// page element and the root canvas.
    /// </summary>
    /// <param name="widthPoints">The width of the page in points, finite and above zero.</param>
    /// <param name="heightPoints">The height of the page in points, finite and above zero.</param>
    /// <param name="language">The language of the deck, a well-formed tag, or <see langword="null"/> for none.</param>
    /// <param name="output">The stream that receives the page; the writer does not close it.</param>
    /// <param name="resources">Writes the resources of the page (<see cref="XpsPageBrushResources.Write"/>).</param>
    /// <returns>The writer, inside the canvas that scales.</returns>
    /// <exception cref="ArgumentException">A size or the language is not valid.</exception>
    internal static FixedPageWriter BeginXaml(double widthPoints, double heightPoints, string? language, Stream output, Action<XmlWriter, string> resources)
    {
        string width = XpsNumberFormat.Units(widthPoints);
        string height = XpsNumberFormat.Units(heightPoints);
        string? lang = language is null ? null : NormalizeLanguage(language);
        XmlWriter xml = SafeXml.CreateWriter(output, new SafeXmlWriterOptions(WriteDeclaration: false));
        output.Write(s_declaration);
        var page = new FixedPageWriter(xml, XamlNamespace);
        xml.WriteStartElement("Canvas", XamlNamespace);
        xml.WriteAttributeString("xmlns", XamlNamespace);
        xml.WriteAttributeString("xmlns", "x", null, XamlLanguageNamespace);
        xml.WriteAttributeString("Width", width);
        xml.WriteAttributeString("Height", height);
        xml.WriteAttributeString("ClipToBounds", "True");
        if (lang is not null)
        {
            xml.WriteAttributeString("xml", "lang", null, lang);
        }

        resources(xml, XamlNamespace);
        page.StartCanvasCore(XpsNumberFormat.PointsToUnitsTransform, clip: null, opacity: null, name: null);
        return page;
    }

    /// <summary>
    /// Wraps an XML writer that stands inside a brush or a resource dictionary, so that the content of a tile or of a shared sub-list can be written with the canvas machinery of a page
    /// (<see cref="XpsPageEmitter"/>): the writer counts the canvas it stands in as the root canvas, which <see cref="Complete"/> never ends. The XML writer stays the property of the caller.
    /// </summary>
    /// <param name="xml">The writer, positioned where canvases may start.</param>
    /// <param name="ns">The namespace of the markup.</param>
    /// <returns>The writer; do not dispose it or complete it.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static FixedPageWriter CreateFragment(XmlWriter xml, string ns)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(ns);
        return new FixedPageWriter(xml, ns) { _openCanvases = 1, _fragment = true };
    }

    /// <summary>
    /// Starts a <c>Canvas</c> inside the current one, with the attributes that differ from their defaults in schema order (FR-XPS-031):
    /// <c>RenderTransform</c>, <c>Clip</c>, <c>Opacity</c>, <c>Name</c>. Close it with <see cref="EndCanvas"/>.
    /// </summary>
    /// <param name="transform">The six members of the transform in the order <c>m11,m12,m21,m22,m31,m32</c> (<see cref="XpsNumberFormat.Matrix(double,double,double,double,double,double)"/>), or <see langword="null"/> for none; the identity is left out.</param>
    /// <param name="clip">The clip geometry in abbreviated syntax with its fill-rule prefix (FR-XPS-022), or <see langword="null"/> for none.</param>
    /// <param name="opacity">The opacity from 0 to 1; 1, the default, is left out.</param>
    /// <param name="name">The <c>Name</c> of the canvas, or <see langword="null"/> for none; a valid XML name without a colon.</param>
    /// <exception cref="InvalidOperationException">The page is complete.</exception>
    /// <exception cref="ArgumentException"><paramref name="opacity"/> is not in 0 to 1, or <paramref name="name"/> is not a valid XML name; nothing is written then.</exception>
    public void StartCanvas(string? transform = null, string? clip = null, double opacity = 1, string? name = null)
    {
        EnsureOpen();
        if (!(opacity >= 0 && opacity <= 1))
        {
            throw new ArgumentException("An opacity is from 0 to 1; the value was " + opacity.ToString("R", CultureInfo.InvariantCulture) + ".", nameof(opacity));
        }

        string? opacityText = XpsNumberFormat.Coordinate(opacity);
        if (string.Equals(opacityText, "1", StringComparison.Ordinal))
        {
            opacityText = null;
        }

        if (string.Equals(transform, "1,0,0,1,0,0", StringComparison.Ordinal))
        {
            transform = null;
        }

        StartCanvasCore(transform, clip, opacityText, name);
    }

    /// <summary>Ends the innermost open canvas that <see cref="StartCanvas"/> started.</summary>
    /// <exception cref="InvalidOperationException">The page is complete, or only the root canvas is open.</exception>
    public void EndCanvas()
    {
        EnsureOpen();
        if (_openCanvases <= 1)
        {
            throw new InvalidOperationException("Only the root canvas is open; Complete closes it.");
        }

        _xml.WriteEndElement();
        _openCanvases--;
    }

    /// <summary>Ends the root canvas and the page and flushes the stream. Every canvas that <see cref="StartCanvas"/> started has to be ended first.</summary>
    /// <exception cref="InvalidOperationException">The page is complete already, or a canvas is still open.</exception>
    public void Complete()
    {
        EnsureOpen();
        if (_fragment)
        {
            throw new InvalidOperationException("A fragment is not a page; its owner ends the elements around it.");
        }

        if (_openCanvases != 1)
        {
            throw new InvalidOperationException("A canvas is still open; end it before the page.");
        }

        _xml.WriteEndElement();
        _xml.WriteEndElement();
        _xml.Flush();
        _openCanvases = 0;
        _completed = true;
    }

    /// <summary>Releases the XML writer. The stream stays open; a page that was not completed is left as far as it was written.</summary>
    public void Dispose()
    {
        _xml.Dispose();
    }

    // Well-formed per BCP 47 (RFC 5646 section 2.1): subtags of 1 to 8 ASCII letters or digits joined by '-'; the first is 2 to 8 letters, or
    // the single letter x (private use) or i (grandfathered). The registry is not consulted.
    private static bool IsLanguageTag(string tag)
    {
        int start = 0;
        for (int index = 0; index <= tag.Length; index++)
        {
            if (index < tag.Length && tag[index] != '-')
            {
                if (!char.IsAsciiLetterOrDigit(tag[index]))
                {
                    return false;
                }

                continue;
            }

            int length = index - start;
            if (length is 0 or > MaxSubtagLength)
            {
                return false;
            }

            if (start == 0)
            {
                for (int i = 0; i < length; i++)
                {
                    if (!char.IsAsciiLetter(tag[i]))
                    {
                        return false;
                    }
                }

                if (length == 1 && tag[0] is not ('x' or 'X' or 'i' or 'I'))
                {
                    return false;
                }
            }

            start = index + 1;
        }

        return true;
    }

    private void EnsureOpen()
    {
        if (_completed)
        {
            throw new InvalidOperationException("The page is complete.");
        }
    }

    private void StartCanvasCore(string? transform, string? clip, string? opacity, string? name)
    {
        if (name is not null && !XpsNameAllocator.IsName(name))
        {
            throw new ArgumentException("The canvas name '" + name + "' is not a valid XML name without a colon.", nameof(name));
        }

        _xml.WriteStartElement("Canvas", _namespace);
        if (transform is not null)
        {
            _xml.WriteAttributeString("RenderTransform", transform);
        }

        if (clip is not null)
        {
            _xml.WriteAttributeString("Clip", clip);
        }

        if (opacity is not null)
        {
            _xml.WriteAttributeString("Opacity", opacity);
        }

        if (name is not null)
        {
            _xml.WriteAttributeString("Name", name);
        }

        _openCanvases++;
    }
}
