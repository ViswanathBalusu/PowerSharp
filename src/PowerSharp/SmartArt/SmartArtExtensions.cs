// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.SmartArt;

namespace PowerSharp.SmartArt;

/// <summary>An entry of an extension list of a SmartArt part (<c>a:ext</c>; FR-SMA-032), also one that PowerSharp does not interpret. A save writes it back unchanged where it was.</summary>
/// <remarks>The link of the data model to its drawing (<c>dsp:dataModelExt</c>) is no such entry: every save makes it anew.</remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ExtensionPayload
{
    internal ExtensionPayload(string? uri, IReadOnlyList<PreservedNamespace> namespaces, string? xml)
    {
        Uri = uri ?? string.Empty;
        Namespaces = namespaces;
        Xml = xml ?? string.Empty;
    }

    /// <summary>Gets what identifies the extension (<c>@uri</c>); empty when the attribute is absent.</summary>
    public string Uri { get; }

    /// <summary>Gets the namespace declarations in effect at the extension that <see cref="Xml"/> needs and does not have itself, those of the prefixes in its markup-compatibility attributes such as <c>mc:Ignorable</c>, in document order.</summary>
    public IReadOnlyList<PreservedNamespace> Namespaces { get; }

    /// <summary>Gets the whole <c>ext</c> element. It declares the prefix of every name in it, also where the file does so further out; everything else is as in the file.</summary>
    public string Xml { get; }

    /// <summary>Returns the identifier of the extension.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return Uri;
    }
}

/// <summary>Finds the extensions among the content that a part of a diagram keeps.</summary>
internal static class SmartArtExtensions
{
    /// <summary>Gets the extensions of an element, not those of an element below it that the model holds as a value.</summary>
    /// <param name="payloads">What was kept, or <see langword="null"/> for nothing.</param>
    /// <returns>The entries in the order of the file.</returns>
    public static IReadOnlyList<ExtensionPayload> Of(IEnumerable<PreservedPayload>? payloads)
    {
        List<ExtensionPayload>? found = null;
        foreach (PreservedPayload payload in payloads ?? [])
        {
            if (payload.Element is not null)
            {
                continue;
            }

            if (payload.Kind == PreservedKind.Extension)
            {
                (found ??= []).Add(new ExtensionPayload(payload.ExtensionUri, payload.Namespaces, payload.Text));
            }
            else if (payload is { Kind: PreservedKind.Element, LocalName: "extLst", NamespaceUri: DataModelReader.Dgm, Text: { } list })
            {
                // Definitions keep their list as one element.
                AddList(found ??= [], list, payload.Namespaces);
            }
        }

        return found is null ? Array.Empty<ExtensionPayload>() : found.AsReadOnly();
    }

    private static void AddList(List<ExtensionPayload> found, string list, IReadOnlyList<PreservedNamespace> namespaces)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false };
        using var reader = XmlReader.Create(new StringReader(list), settings);
        _ = reader.MoveToContent();
        _ = reader.Read();
        while (reader.Depth > 0)
        {
            if (reader.NodeType == XmlNodeType.Element && reader is { LocalName: "ext", NamespaceURI: PptxNames.DrawingMl })
            {
                string? uri = reader.GetAttribute("uri");

                // Moves to what follows the element.
                found.Add(new ExtensionPayload(uri, namespaces, reader.ReadOuterXml()));
            }
            else
            {
                reader.Skip();
            }
        }
    }
}
