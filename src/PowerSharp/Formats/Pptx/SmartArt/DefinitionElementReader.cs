// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// One element of a definition part while it is read: its attributes, and what it keeps only to be written back. Unknown
/// attributes and children, the extension lists and the content that markup compatibility leaves out go to the preservation data of the
/// element they stand in (FR-SMA-075, SR-SMA-063).
/// </summary>
internal sealed class DefinitionElementReader
{
    internal const string DiagramNamespace = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private readonly Holder _holder;
    private readonly PreservedXmlRecorder.FrameScope? _frame;
    private Dictionary<string, string>? _raw;

    private DefinitionElementReader(PptxPartReader reader, PreservedXmlRecorder recorder, Holder holder, bool enter)
    {
        Reader = reader;
        Recorder = recorder;
        _holder = holder;
        _frame = enter ? recorder.Enter(holder) : null;
    }

    public PptxPartReader Reader { get; }

    public PreservedXmlRecorder Recorder { get; }

    /// <summary>Gets the values that the model cannot express, keyed by attribute.</summary>
    public IDictionary<string, string> Raw => _raw ??= new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Starts the root element; the recorder attaches to the reader, so call it before the first node is read.</summary>
    public static DefinitionElementReader Root(PptxReadContext context, PptxPartReader reader)
    {
        var holder = new Holder();
        return new DefinitionElementReader(reader, new PreservedXmlRecorder(reader, holder, context.Scope), holder, enter: false);
    }

    /// <summary>Starts the element that the reader is on and keeps the attributes that are not <paramref name="known"/>.</summary>
    public DefinitionElementReader Child(params ReadOnlySpan<string> known)
    {
        var element = new DefinitionElementReader(Reader, Recorder, new Holder(), enter: true);
        element.Attributes(known);
        return element;
    }

    /// <summary>Keeps the attributes of the element the reader is on that are not <paramref name="known"/>; <c>r:blip</c> is always known.</summary>
    public void Attributes(params ReadOnlySpan<string> known)
    {
        string[] names = known.ToArray();
        _ = Recorder.RecordUnknownAttributes((ns, local) =>
            (ns.Length == 0 && Array.IndexOf(names, local) >= 0) || (ns == RelationshipsNamespace && local == "blip"));
    }

    /// <summary>Visits the children of the element the reader is on. A child that <paramref name="visit"/> does not read is preserved.</summary>
    public void Children(Func<string, bool> visit)
    {
        if (Reader.IsEmptyElement)
        {
            return;
        }

        string namespaceUri = Reader.NamespaceURI;
        string localName = Reader.LocalName;
        int depth = Reader.Depth;
        for (int index = 0; FillReader.NextChild(Reader, depth); index++)
        {
            if (Reader.NamespaceURI != DiagramNamespace || !visit(Reader.LocalName))
            {
                Recorder.OnUnhandledChild(
                    new PptxUnhandledChild(PartKind.DiagramLayout, namespaceUri, localName, Reader.NamespaceURI, Reader.LocalName, index, 0), Reader);
            }
        }
    }

    /// <summary>
    /// Visits the children of a list element that has no object of its own, such as <c>catLst</c>: what is unknown in it goes to
    /// this element, and its place in the file is kept with the payload.
    /// </summary>
    public void Wrapped(Func<string, bool> visit)
    {
        Attributes();
        Unknowns(visit);
    }

    /// <summary>The children of <see cref="Wrapped"/>, for an element whose attributes are already handled.</summary>
    public void Unknowns(Func<string, bool> visit)
    {
        if (Reader.IsEmptyElement)
        {
            return;
        }

        int depth = Reader.Depth;
        for (int index = 0; FillReader.NextChild(Reader, depth); index++)
        {
            if (Reader.NamespaceURI != DiagramNamespace || !visit(Reader.LocalName))
            {
                _ = Recorder.RecordElement(PreservedAnchor.BeforeChild(index));
            }
        }
    }

    /// <summary>Reads an element with attributes only: its unknown content goes to its own preservation data.</summary>
    public void Leaf()
    {
        Children(static _ => false);
    }

    public string? Text(string name)
    {
        return Reader.GetAttribute(name);
    }

    /// <summary>Returns a string attribute whose schema default is the empty string.</summary>
    public string? Optional(string name)
    {
        string? value = Reader.GetAttribute(name);
        return string.IsNullOrEmpty(value) ? null : value;
    }

    public TEnum Token<TEnum>(string name, TEnum absent, string? key = null)
        where TEnum : unmanaged, Enum
    {
        string? text = Reader.GetAttribute(name);
        if (text is null)
        {
            return absent;
        }

        TEnum value = DiagramTokens.Parse<TEnum>(text);
        if (!IsKnown(value))
        {
            Raw[key ?? name] = text;
        }

        return value;
    }

    public bool Boolean(string name, bool absent, string? key = null)
    {
        string? text = Reader.GetAttribute(name);
        if (text is null)
        {
            return absent;
        }

        if (DiagramTokens.TryParseBoolean(text, out bool value))
        {
            return value;
        }

        Raw[key ?? name] = text;
        return absent;
    }

    public int Integer(string name, int absent, string? key = null)
    {
        string? text = Reader.GetAttribute(name);
        if (text is null)
        {
            return absent;
        }

        if (DiagramTokens.TryParseInteger(text, out int value))
        {
            return value;
        }

        Raw[key ?? name] = text;
        return absent;
    }

    public uint Unsigned(string name, uint absent)
    {
        string? text = Reader.GetAttribute(name);
        if (text is null)
        {
            return absent;
        }

        if (uint.TryParse(text.AsSpan().Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out uint value))
        {
            return value;
        }

        Raw[name] = text;
        return absent;
    }

    public double Number(string name, double absent)
    {
        string? text = Reader.GetAttribute(name);
        if (text is null)
        {
            return absent;
        }

        if (DiagramTokens.TryParseDouble(text, out double value))
        {
            return value;
        }

        Raw[name] = text;
        return absent;
    }

    /// <summary>Ends the element, after its children, and returns what it keeps.</summary>
    public DefinitionPreservation Close()
    {
        _frame?.Dispose();
        return _holder.HasPreserved || _raw is { Count: > 0 }
            ? new DefinitionPreservation(_holder.HasPreserved ? _holder.Preserved : null, _raw)
            : DefinitionPreservation.None;
    }

    private static bool IsKnown<TEnum>(TEnum value)
        where TEnum : unmanaged, Enum
    {
        // Unknown is the member after the last token.
        return System.Runtime.CompilerServices.Unsafe.As<TEnum, int>(ref value) < DiagramTokens.Tokens<TEnum>().Count;
    }

    // Takes the payloads of one element from the recorder; the model keeps them as plain data.
    private sealed class Holder : ModelNode;
}
