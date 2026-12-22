// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Limits;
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
    private readonly LimitState _limit;
    private readonly PreservedXmlRecorder.FrameScope? _frame;
    private Dictionary<string, string>? _raw;
    private List<string>? _wrapped;

    private DefinitionElementReader(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder recorder, Holder holder, LimitState limit, bool enter)
    {
        _limit = limit;
        Context = context;
        Reader = reader;
        Recorder = recorder;
        _holder = holder;
        _frame = enter ? recorder.Enter(holder) : null;
    }

    public PptxReadContext Context { get; }

    public PptxPartReader Reader { get; }

    public PreservedXmlRecorder Recorder { get; }

    /// <summary>Gets the values that the model cannot express, and declared defaults, keyed by attribute.</summary>
    public IDictionary<string, string> Raw => _raw ??= new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets the limit that the part breaks, or <see langword="null"/>. What was read of the part is incomplete then.</summary>
    public DiagramLimit? Limit => _limit.Broken;

    /// <summary>Checks the nesting of the layout elements (spec 18 section 8.3); the root layout node is the first level.</summary>
    /// <returns><see langword="false"/> when the element the reader is on is too deep, so that its children must not be read.</returns>
    public bool TryNest()
    {
        int most = Context.Scope.Limits.SmartArtMaxDefinitionDepth;
        if (Reader.Depth > most)
        {
            _limit.Broken = new DiagramLimit(nameof(ResourceLimits.SmartArtMaxDefinitionDepth), most);
        }

        return _limit.Broken is null;
    }

    /// <summary>Starts the root element; the recorder attaches to the reader, so call it before the first node is read.</summary>
    public static DefinitionElementReader Root(PptxReadContext context, PptxPartReader reader)
    {
        var holder = new Holder();
        return new DefinitionElementReader(context, reader, new PreservedXmlRecorder(reader, holder, context.Scope), holder, new LimitState(), enter: false);
    }

    /// <summary>Moves to the root element of a definition.</summary>
    /// <returns><see langword="false"/> when the root is another element.</returns>
    public bool TryStart(string localName)
    {
        if (Reader.MoveToContent() == XmlNodeType.Element && Reader.NamespaceURI == DiagramNamespace && Reader.LocalName == localName)
        {
            return true;
        }

        Recorder.Complete();
        return false;
    }

    /// <summary>Ends the root element: reads the rest of the part, where damage counts as well, and returns what the root keeps.</summary>
    public DefinitionPreservation CloseRoot()
    {
        while (Reader.Read())
        {
        }

        DefinitionPreservation kept = Close();
        Recorder.Complete();
        return kept;
    }

    /// <summary>Starts the element that the reader is on and keeps the attributes that are not <paramref name="known"/>.</summary>
    public DefinitionElementReader Child(params ReadOnlySpan<string> known)
    {
        var element = new DefinitionElementReader(Context, Reader, Recorder, new Holder(), _limit, enter: true);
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
        ChildrenOfAny((namespaceUri, name) => namespaceUri == DiagramNamespace && visit(name));
    }

    /// <summary>Visits the children of the element the reader is on, whatever their namespace. A child that <paramref name="visit"/> does not read is preserved.</summary>
    public void ChildrenOfAny(Func<string, string, bool> visit)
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
            if (!visit(Reader.NamespaceURI, Reader.LocalName))
            {
                Recorder.OnUnhandledChild(
                    new PptxUnhandledChild(PartKind.DiagramLayout, namespaceUri, localName, Reader.NamespaceURI, Reader.LocalName, index, 0), Reader);
            }
        }
    }

    /// <summary>
    /// Reads a child element that has no object of its own, such as <c>catLst</c>: what is unknown in it goes to this element, with the path of the child and the number of
    /// its children in front that were read (<see cref="ValueElementContent"/>).
    /// </summary>
    /// <param name="path">The path of the child in this element.</param>
    /// <param name="visit">Reads a child of the diagram namespace.</param>
    /// <param name="known">The attributes that are read.</param>
    public void Wrapped(string path, Func<string, bool> visit, params string[] known)
    {
        WrappedOfAny(path, (namespaceUri, name) => namespaceUri == DiagramNamespace && visit(name), known);
    }

    /// <summary>Does what <see cref="Wrapped"/> does for children of any namespace.</summary>
    public void WrappedOfAny(string path, Func<string, string, bool> visit, params string[] known)
    {
        (_wrapped ??= []).Add(path);
        ValueElementContent.ReadAttributes(Recorder, path, known);
        if (Reader.IsEmptyElement)
        {
            return;
        }

        int depth = Reader.Depth;
        int position = 0;
        while (FillReader.NextChild(Reader, depth))
        {
            if (visit(Reader.NamespaceURI, Reader.LocalName))
            {
                position++;
            }
            else
            {
                ValueElementContent.ReadChild(Recorder, path, position);
            }
        }
    }

    /// <summary>
    /// Keeps the unknown attributes of a child element of DrawingML content, such as <c>dgm:sp3d</c>, whose content another reader reads next.
    /// </summary>
    public void WrappedAttributes(string path, params string[] known)
    {
        ValueElementContent.ReadAttributes(Recorder, path, known);
        _ = Reader.MoveToElement();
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
        if (value is { Length: 0 })
        {
            Raw[name] = value;
        }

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
        if (!IsKnown(value) || EqualityComparer<TEnum>.Default.Equals(value, absent))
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

        if (DiagramTokens.TryParseBoolean(text, out bool value) && value != absent)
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

        if (DiagramTokens.TryParseInteger(text, out int value) && value != absent)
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

        if (uint.TryParse(text.AsSpan().Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out uint value) && value != absent)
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

        if (DiagramTokens.TryParseDouble(text, out double value) && !value.Equals(absent))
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
        return _holder.HasPreserved || _raw is { Count: > 0 } || _wrapped is not null
            ? new DefinitionPreservation(_holder.HasPreserved ? _holder.Preserved : null, _raw) { Wrappers = _wrapped ?? [] }
            : DefinitionPreservation.None;
    }

    private static bool IsKnown<TEnum>(TEnum value)
        where TEnum : unmanaged, Enum
    {
        // Unknown is the member after the last token.
        return System.Runtime.CompilerServices.Unsafe.As<TEnum, int>(ref value) < DiagramTokens.Tokens<TEnum>().Count;
    }

    // One for all elements of a part.
    private sealed class LimitState
    {
        public DiagramLimit? Broken { get; set; }
    }

    // Takes the payloads of one element from the recorder; the model keeps them as plain data.
    private sealed class Holder : ModelNode;
}
