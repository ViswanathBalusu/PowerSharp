// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Formats.Pptx;

/// <summary>An open element of a part, as <see cref="FirstEditionConstraints"/> looks at it.</summary>
/// <param name="NamespaceUri">The Transitional namespace.</param>
/// <param name="LocalName">The local name.</param>
/// <param name="HasEvent">Whether the element has an attribute <c>evt</c> with a value other than <c>none</c>.</param>
internal readonly record struct FirstEditionElement(string NamespaceUri, string LocalName, bool HasEvent);

/// <summary>
/// What <see cref="OoxmlConformance.Ecma376First"/> output writes differently from Transitional output, besides leaving out <c>conformance</c> and writing
/// percentages and measures as integers (spec 21 section 6.9, FR-PPTX-185).
/// </summary>
/// <remarks>
/// <para>
/// <b>Password to modify.</b> The first edition does not have the ISO form of <c>p:modifyVerifier</c> (<c>algorithmName</c>, <c>hashValue</c>, <c>saltValue</c>, <c>spinValue</c>). It is written in
/// the form of ECMA-376 1st edition Part 4 section 4.3.1.17, which names the hash by its CryptoAPI identifier. Both forms hash the same way ([MS-OI29500] 2.1.1104), so that the password stays the
/// one that was set.
/// </para>
/// <para>
/// <b>Source of the other constructs.</b> The notes of [MS-OE376] revision 4.1 (2022-08-16) on Part 4 chapters 4 (PresentationML) and 5 (DrawingML) that say that PowerPoint or Office "does not
/// support", "does not allow" or "does not implement" something. The section is given with each construct below. Most are left out; three have a form that Office reads and are written in it: the
/// underline <c>words</c> as <c>sng</c>, which Office shows for it, the scatter style <c>none</c> as <c>lineMarker</c>, and the fill <c>a:grpFill</c> of a background, which has no group, as
/// <c>a:noFill</c>.
/// </para>
/// <para>
/// <b>What the notes name and this output keeps.</b>
/// </para>
/// <list type="bullet">
/// <item>What PowerPoint itself writes into its files, so that every reader has met it, and whose loss would change a slide: <c>a:lumOff</c> and <c>a:satOff</c> (5.1.2.2.21, 5.1.2.2.28), the
/// <c>panose</c> of <c>a:latin</c> (5.1.5.3.7), <c>additive="base"</c> (4.8.32), <c>p:bldP@autoUpdateAnimBg</c> (4.6.16), the anchors <c>just</c> and <c>dist</c> (5.1.12.60) and
/// <c>c:showLeaderLines</c> of a chart group (5.7.2.49).</item>
/// <item>What cannot be left out, because the element around it requires it or loses its meaning: the colors of <c>a:clrScheme</c>, <c>p:from</c> and <c>p:to</c> (5.1.4.1, 4.6.44, 4.6.90), the
/// value of <c>p:progress</c> (4.6.57), the time nodes of <c>p:tnLst</c> (4.6.87), <c>c:delete</c> of the labels of a chart group (5.7.2.49), and <c>cdr:graphicFrame</c> (5.8.2.12).</item>
/// <item>Limits on numbers and lengths, which concern a value and not a construct, and the notes on VML, SpreadsheetML and WordprocessingML drawings.</item>
/// </list>
/// <para>
/// Extensions stay in <c>extLst</c>, which a first-edition reader ignores.
/// </para>
/// </remarks>
internal static class FirstEditionConstraints
{
    private const string Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string ChartDrawing = "http://schemas.openxmlformats.org/drawingml/2006/chartDrawing";
    private const string ModifyVerifier = "modifyVerifier";

    /// <summary>Tells whether an element is left out with everything in it.</summary>
    /// <param name="namespaceUri">The Transitional namespace of the element.</param>
    /// <param name="element">The local name of the element.</param>
    /// <param name="value">The attribute <c>val</c> of the element, or <see langword="null"/>.</param>
    /// <param name="ancestors">The open elements, the outermost first.</param>
    /// <returns><see langword="true"/> when the first-edition output does not have the element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ancestors"/> is <see langword="null"/>.</exception>
    public static bool IsOmitted(string namespaceUri, string element, string? value, List<FirstEditionElement> ancestors)
    {
        ArgumentNullException.ThrowIfNull(ancestors);
        FirstEditionElement parent = Ancestor(ancestors, 0);
        FirstEditionElement grandparent = Ancestor(ancestors, 1);
        return namespaceUri switch
        {
            PptxNames.PresentationMl => element switch
            {
                "controls" => Is(parent, PptxNames.PresentationMl, "cSld") && grandparent.LocalName is "handoutMaster" or "notes" or "notesMaster", // 4.4.1.15
                "ph" => Is(parent, PptxNames.PresentationMl, "nvPr") && grandparent.LocalName is "nvCxnSpPr" or "nvGrpSpPr", // 4.4.1.30
                "rtn" or "tgtEl" or "tn" => Is(parent, PptxNames.PresentationMl, "cond") && !parent.HasEvent, // 4.6.31
                _ => false,
            },
            PptxNames.DrawingMl => element switch
            {
                "schemeClr" => Is(parent, PptxNames.PresentationMl, "clrMru"), // 4.3.1.4
                "grpFill" => Is(parent, Chart, "spPr"), // 5.7.2.198
                "hlinkClick" or "hlinkHover" => Is(parent, ChartDrawing, "cNvPr"), // 5.8.2.7
                _ => false,
            },
            Chart => element switch
            {
                "bubble3D" => Is(parent, Chart, "bubbleChart"), // 5.7.2.20
                "dLbl" or "leaderLines" or "numFmt" or "spPr" or "txPr" when Is(parent, Chart, "dLbls") => grandparent.LocalName != "ser", // 5.7.2.49
                "marker" => Is(parent, Chart, "ser") && Is(grandparent, Chart, "line3DChart"), // 5.7.2.106
                "txPr" => Is(parent, Chart, "pivotFmt"), // 5.7.2.143
                "splitType" => value is null or "auto", // 5.7.3.45
                _ => false,
            },
            _ => false,
        };
    }

    /// <summary>Gets the local name that an element is written with.</summary>
    /// <param name="namespaceUri">The Transitional namespace of the element.</param>
    /// <param name="element">The local name of the element.</param>
    /// <param name="ancestors">The open elements, the outermost first.</param>
    /// <returns>The name; that of the element itself unless the first edition needs another one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ancestors"/> is <see langword="null"/>.</exception>
    public static string NameOf(string namespaceUri, string element, List<FirstEditionElement> ancestors)
    {
        ArgumentNullException.ThrowIfNull(ancestors);

        // 4.4.1.2: the background must have a fill, so the one that means nothing there becomes no fill.
        return element == "grpFill" && namespaceUri == PptxNames.DrawingMl && Is(Ancestor(ancestors, 0), PptxNames.PresentationMl, "bgPr") ? "noFill" : element;
    }

    /// <summary>Rewrites the attributes of an element into those of the first edition; an element without such a form is left as it is.</summary>
    /// <param name="namespaceUri">The Transitional namespace of the element.</param>
    /// <param name="element">The local name of the element.</param>
    /// <param name="attributes">The attributes of its start tag.</param>
    /// <param name="ancestors">The open elements, the outermost first.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Apply(string namespaceUri, string element, List<(string Prefix, string LocalName, string NamespaceUri, string Value)> attributes, List<FirstEditionElement> ancestors)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(ancestors);
        for (int i = attributes.Count - 1; i >= 0; i--)
        {
            (string prefix, string name, string attributeUri, string value) = attributes[i];
            if (attributeUri.Length != 0)
            {
                continue;
            }

            if (IsOmittedAttribute(namespaceUri, element, name, value, ancestors))
            {
                attributes.RemoveAt(i);
            }
            else if (namespaceUri == PptxNames.DrawingMl && name == "u" && value == "words" && element is "rPr" or "defRPr" or "endParaRPr")
            {
                attributes[i] = (prefix, name, attributeUri, "sng"); // 5.1.12.82
            }
            else if (namespaceUri == Chart && element == "scatterStyle" && name == "val" && value == "none")
            {
                attributes[i] = (prefix, name, attributeUri, "lineMarker"); // 5.7.3.40
            }
        }

        if (string.Equals(element, ModifyVerifier, StringComparison.Ordinal) && string.Equals(namespaceUri, PptxNames.PresentationMl, StringComparison.Ordinal))
        {
            RewriteVerifier(attributes);
        }
    }

    private static bool IsOmittedAttribute(string namespaceUri, string element, string attribute, string value, List<FirstEditionElement> ancestors)
    {
        return namespaceUri switch
        {
            PptxNames.PresentationMl => (element, attribute) switch
            {
                ("htmlPubPr", "title") => true, // 4.3.1.13
                ("nvPr", "isPhoto") => Is(Ancestor(ancestors, 0), PptxNames.PresentationMl, "nvGrpSpPr"), // 4.4.1.30
                ("animScale", "zoomContents") => true, // 4.6.6
                ("bldOleChart", "animBg") => true, // 4.6.15
                ("cTn", "syncBehavior") => true, // 4.6.33
                ("cTn", "masterRel") => value == "lastClick", // 4.8.47
                ("cBhvr", "additive") => value is "mult" or "none", // 4.8.32
                _ => false,
            },
            PptxNames.DrawingMl => (element, attribute) switch
            {
                ("graphicFrameLocks", "noMove" or "noResize") => true, // 5.1.2.1.19
                ("blip", "cstate") => value == "hqprint", // 5.1.12.12
                _ => false,
            },
            ChartDrawing => (element, attribute) switch
            {
                ("blipFill", "dpi") => true, // 5.8.2.2
                ("sp", "fLocksText") => true, // 5.8.2.22
                ("xfrm", "flipH" or "flipV" or "rot") => true, // 5.8.2.28
                _ => false,
            },
            _ => false,
        };
    }

    private static bool Is(FirstEditionElement element, string namespaceUri, string localName)
    {
        return string.Equals(element.LocalName, localName, StringComparison.Ordinal) && string.Equals(element.NamespaceUri, namespaceUri, StringComparison.Ordinal);
    }

    // The element that many levels up; the elements of markup compatibility stand for what is in them.
    private static FirstEditionElement Ancestor(List<FirstEditionElement> ancestors, int level)
    {
        for (int i = ancestors.Count - 1; i >= 0; i--)
        {
            if (!string.Equals(ancestors[i].NamespaceUri, PptxNames.MarkupCompatibility, StringComparison.Ordinal) && level-- == 0)
            {
                return ancestors[i];
            }
        }

        return new FirstEditionElement(string.Empty, string.Empty, HasEvent: false);
    }

    private static void RewriteVerifier(List<(string Prefix, string LocalName, string NamespaceUri, string Value)> attributes)
    {
        // An algorithm that has no identifier stays in the ISO form: rewriting it would lose the name of the hash.
        (string Provider, string Sid)? hash = Value(attributes, "algorithmName") switch
        {
            "SHA-1" => ("rsaFull", "4"),
            "SHA-256" => ("rsaAES", "12"),
            "SHA-384" => ("rsaAES", "13"),
            "SHA-512" => ("rsaAES", "14"),
            _ => null,
        };
        if (hash is not { } known || Value(attributes, "hashValue") is not { } hashValue || Value(attributes, "saltValue") is not { } saltValue)
        {
            return;
        }

        string spin = Value(attributes, "spinValue") ?? "0";
        _ = attributes.RemoveAll(static attribute => attribute.NamespaceUri.Length == 0
            && attribute.LocalName is "algorithmName" or "hashValue" or "saltValue" or "spinValue");
        foreach ((string name, string value) in new[]
        {
            ("cryptProviderType", known.Provider),
            ("cryptAlgorithmClass", "hash"),
            ("cryptAlgorithmType", "typeAny"),
            ("cryptAlgorithmSid", known.Sid),
            ("spinCount", spin),
            ("saltData", saltValue),
            ("hashData", hashValue),
        })
        {
            attributes.Add((string.Empty, name, string.Empty, value));
        }
    }

    private static string? Value(List<(string Prefix, string LocalName, string NamespaceUri, string Value)> attributes, string name)
    {
        foreach ((string _, string localName, string namespaceUri, string value) in attributes)
        {
            if (namespaceUri.Length == 0 && string.Equals(localName, name, StringComparison.Ordinal))
            {
                return value;
            }
        }

        return null;
    }
}
