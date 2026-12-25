// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The attributes of one element in schema order (FR-PPTX-062): the names a <see cref="PptxXmlWriter"/> checks the attributes of that element against.
/// </summary>
/// <remarks>A mapper keeps one instance for each element type that it writes, in a static field. A name with a prefix is written as <c>r:id</c>.</remarks>
internal sealed class PptxAttributeOrder
{
    private readonly Dictionary<string, int> _index;

    /// <summary>Initializes the order.</summary>
    /// <param name="names">The attribute names in the order of the schema, each once.</param>
    /// <exception cref="ArgumentNullException"><paramref name="names"/> or one of its entries is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="names"/> lists a name twice.</exception>
    public PptxAttributeOrder(params string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        _index = new Dictionary<string, int>(names.Length, StringComparer.Ordinal);
        for (int i = 0; i < names.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(names[i], nameof(names));
            if (!_index.TryAdd(names[i], i))
            {
                throw new ArgumentException("An attribute is listed twice: " + names[i], nameof(names));
            }
        }
    }

    /// <summary>Gets the schema position of an attribute.</summary>
    /// <param name="name">The attribute name, with its prefix if it has one.</param>
    /// <returns>The zero-based position, or -1 when the element has no such attribute.</returns>
    public int IndexOf(string name)
    {
        return _index.TryGetValue(name, out int position) ? position : -1;
    }
}

/// <summary>
/// Writes the XML of one PPTX part the way PowerPoint does and the way the spec fixes it (spec 21 section 6.8, FR-PPTX-060 to FR-PPTX-062): UTF-8 without a byte order
/// mark, the declaration <c>&lt;?xml version="1.0" encoding="UTF-8" standalone="yes"?&gt;</c> and CR LF, no indentation, and every namespace declaration on the
/// root element in the order of <see cref="NamespaceOrder"/>; its attribute helpers write values with the chapter 04 codecs of the target conformance class.
/// </summary>
/// <remarks>
/// <para>
/// <b>Stream.</b> The framework writer comes from <see cref="SafeXml.CreateWriter"/>, which fixes the bytes (no indentation, line breaks and tabs in attribute values as
/// character references, the same output in every culture and on every platform). The writer does not close the stream; <see cref="Complete"/> checks that every element
/// was ended and flushes.
/// </para>
/// <para>
/// <b>Attributes.</b> An attribute helper writes into the start tag of the element that was started last; it fails when a child, a text or the end of the element
/// came first. With a <see cref="PptxAttributeOrder"/> given to <see cref="StartElement"/> or <see cref="StartRoot(string, NamespaceOrder, PptxAttributeOrder?)"/>, the helpers also fail when an attribute is not one of the
/// element, is repeated, or is written after one that follows it in the schema, which a test of the mapper then catches. The <c>omitWhen</c> parameters leave out
/// an attribute that holds its schema default, which is how PowerPoint writes.
/// </para>
/// <para>
/// <b>Values.</b> Booleans are <c>1</c> and <c>0</c> (SR-CORE-042), coordinates are integer EMU (FR-CORE-254), angles integer 1/60,000 degrees, percentages integers in
/// Transitional and in the first edition of ECMA-376 and percent strings in Strict (FR-CORE-274, FR-CORE-275), colours six uppercase hex digits and GUIDs uppercase
/// with braces. A value outside the range of its simple type is clamped by the codec and reported once for each part and element with PS0420 (FR-CORE-252, SR-CORE-026).
/// </para>
/// <para>
/// <b>Strict names.</b> The writer writes the Transitional names that the model uses; the translation of the namespaces and the relationship types of a Strict package
/// (SR-PPTX-004) is applied by the layer that owns it, which is given <see cref="Writer"/> or the finished part.
/// </para>
/// <para>The writer belongs to one thread.</para>
/// </remarks>
internal sealed class PptxXmlWriter : IDisposable
{
    // The longest text of a simple type is a braced GUID (38 characters).
    private const int ValueBufferLength = 64;

    private static readonly DiagnosticDescriptor s_valueClamped = new(
        DiagnosticCode.Parse("PS0420", CultureInfo.InvariantCulture),
        "ValueClampedOnWrite",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.MinorFormattingLoss,
        CompositeFormatTemplate.Parse("A writer clamped a model value to its schema range."),
        "ps0420");

    private readonly XmlWriter _writer;
    private readonly OperationScope _scope;
    private readonly string _partName;
    private readonly List<string> _path = [];
    private readonly char[] _buffer = new char[ValueBufferLength];
    private PptxAttributeOrder? _order;
    private int _lastAttribute = -1;
    private bool _inStartTag;
    private bool _rootStarted;
    private bool _disposed;

    /// <summary>Initializes a writer and writes the declaration.</summary>
    /// <param name="output">The stream that receives the part. The writer does not close it; dispose the writer or call <see cref="Complete"/> before using the stream.</param>
    /// <param name="scope">The operation, which receives the diagnostics of the writer.</param>
    /// <param name="partName">The part name that diagnostics name.</param>
    /// <param name="conformance">The conformance class that the values are formatted for: Transitional, Strict or the first edition of ECMA-376; not <see cref="OoxmlConformance.AsLoaded"/>, which the save resolves first.</param>
    /// <param name="omitsInheritedDeclarations"><see langword="true"/> to write kept XML without the namespace declarations that it inherits (<see cref="BranchTrackingXmlWriter.OmitsInheritedDeclarations"/>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/>, <paramref name="scope"/> or <paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is <see cref="OoxmlConformance.AsLoaded"/> or not a defined value.</exception>
    public PptxXmlWriter(Stream output, OperationScope scope, string partName, OoxmlConformance conformance = OoxmlConformance.Transitional, bool omitsInheritedDeclarations = false)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(partName);
        if (conformance is not (OoxmlConformance.Transitional or OoxmlConformance.Strict or OoxmlConformance.Ecma376First))
        {
            throw new ArgumentOutOfRangeException(nameof(conformance), conformance, "The conformance class of a write is Transitional, Strict or Ecma376First.");
        }

        _scope = scope;
        _partName = partName;
        Conformance = conformance;
        Syntax = conformance == OoxmlConformance.Strict ? OoxmlValueSyntax.Strict : OoxmlValueSyntax.Transitional;
        _writer = new BranchTrackingXmlWriter(SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default)) { OmitsInheritedDeclarations = omitsInheritedDeclarations, Output = output };
    }

    /// <summary>Gets the conformance class that the values are formatted for.</summary>
    public OoxmlConformance Conformance { get; }

    /// <summary>Gets the value syntax of the conformance class: Strict for Strict, Transitional for the others.</summary>
    public OoxmlValueSyntax Syntax { get; }

    /// <summary>
    /// Gets the XML writer, for code that copies preserved XML into the part; the checks of this class do not see what is written through it. It is a
    /// <see cref="BranchTrackingXmlWriter"/> over the framework writer, so that an <c>mc:AlternateContent</c> block and the content read from it are written once.
    /// </summary>
    public XmlWriter Writer => _writer;

    /// <summary>Gets the number of elements that are open.</summary>
    public int Depth => _path.Count;

    /// <summary>Gets the operation of the save, whose diagnostics the writers of the part report to.</summary>
    public OperationScope Scope => _scope;

    /// <summary>Gets the part name that diagnostics and exceptions of the write name.</summary>
    public string PartName => _partName;

    /// <summary>Starts the root element and writes all namespace declarations on it in the order of <see cref="NamespaceOrder"/> (FR-PPTX-060, FR-PPTX-061).</summary>
    /// <param name="localName">The local name of the root element; its prefix and namespace are those of <paramref name="namespaces"/>.</param>
    /// <param name="namespaces">The namespaces the part uses, including the root's own.</param>
    /// <param name="attributes">The schema order of the attributes of the root, or <see langword="null"/> to leave their order unchecked.</param>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> or <paramref name="namespaces"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root was started already.</exception>
    public void StartRoot(string localName, NamespaceOrder namespaces, PptxAttributeOrder? attributes = null)
    {
        ArgumentNullException.ThrowIfNull(localName);
        ArgumentNullException.ThrowIfNull(namespaces);
        ThrowIfDisposed();
        if (_rootStarted)
        {
            throw new InvalidOperationException("The root element was started already.");
        }

        _rootStarted = true;
        _writer.WriteStartElement(namespaces.RootPrefix, localName, namespaces.RootNamespace);
        namespaces.WriteTo(_writer);
        Opened(namespaces.RootPrefix, localName, attributes);
    }

    /// <summary>
    /// Starts the root element with the namespace declarations of <paramref name="namespaces"/> and the markup-compatibility attributes of <paramref name="mce"/>
    /// (FR-PPTX-060, FR-PPTX-061, FR-PKG-280, SR-PPTX-040): the declarations in the order of <see cref="NamespaceOrder"/>, followed by any that
    /// <paramref name="mce"/> adds, then <c>mc:Ignorable</c> and the other markup-compatibility attributes that it was given, before the schema attributes of the root.
    /// </summary>
    /// <param name="localName">The local name of the root element; its prefix and namespace are those of <paramref name="namespaces"/>.</param>
    /// <param name="namespaces">The namespaces the part uses, including the root's own and, when <paramref name="mce"/> writes attributes, <c>mc</c>.</param>
    /// <param name="mce">The markup-compatibility writer of the part, whose root has not been written.</param>
    /// <param name="attributes">The schema order of the other attributes of the root, or <see langword="null"/> to leave their order unchecked.</param>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/>, <paramref name="namespaces"/> or <paramref name="mce"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root was started already, or <paramref name="mce"/> has written a root.</exception>
    public void StartRoot(string localName, NamespaceOrder namespaces, MceWriter mce, PptxAttributeOrder? attributes = null)
    {
        ArgumentNullException.ThrowIfNull(localName);
        ArgumentNullException.ThrowIfNull(namespaces);
        ArgumentNullException.ThrowIfNull(mce);
        ThrowIfDisposed();
        if (_rootStarted)
        {
            throw new InvalidOperationException("The root element was started already.");
        }

        if (mce.IsRootWritten)
        {
            throw new InvalidOperationException("The markup-compatibility writer has written a root already.");
        }

        _rootStarted = true;
        _writer.WriteStartElement(namespaces.RootPrefix, localName, namespaces.RootNamespace);
        mce.WriteRootDeclarations(_writer, namespaces.ToDeclarations());
        Opened(namespaces.RootPrefix, localName, attributes);
    }

    /// <summary>Starts a child element whose prefix the root declares.</summary>
    /// <param name="prefix">The prefix.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="attributes">The schema order of its attributes, or <see langword="null"/> to leave their order unchecked.</param>
    /// <exception cref="ArgumentNullException"><paramref name="prefix"/> or <paramref name="localName"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root was not started.</exception>
    /// <exception cref="ArgumentException">The prefix is not declared by the root.</exception>
    public void StartElement(string prefix, string localName, PptxAttributeOrder? attributes = null)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(localName);
        ThrowIfDisposed();
        ThrowIfNoRoot();
        _writer.WriteStartElement(prefix, localName, null);
        Opened(prefix, localName, attributes);
    }

    /// <summary>Ends the element that was started last; an element without content is written in the short form <c>&lt;x /&gt;</c> of the framework writer.</summary>
    /// <exception cref="InvalidOperationException">No element is open.</exception>
    public void EndElement()
    {
        ThrowIfDisposed();
        if (_path.Count == 0)
        {
            throw new InvalidOperationException("No element is open.");
        }

        _writer.WriteEndElement();
        _path.RemoveAt(_path.Count - 1);
        LeaveStartTag();
    }

    /// <summary>Writes character data, escaped; a character that XML 1.0 forbids must have been replaced before (chapter 04's <c>EncodeXstring</c>).</summary>
    /// <param name="text">The text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No element is open.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> has a character that XML 1.0 forbids.</exception>
    public void WriteText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ThrowIfDisposed();
        ThrowIfNoRoot();
        _writer.WriteString(text);
        LeaveStartTag();
    }

    /// <summary>Checks that the root and every element were ended, and flushes the writer.</summary>
    /// <exception cref="InvalidOperationException">An element is still open or no root was written.</exception>
    public void Complete()
    {
        ThrowIfDisposed();
        if (!_rootStarted)
        {
            throw new InvalidOperationException("The part has no root element.");
        }

        if (_path.Count != 0)
        {
            throw new InvalidOperationException("The element " + _path[^1] + " was not ended.");
        }

        _writer.Flush();
    }

    // ---- attributes --------------------------------------------------------------------------------------------------------------------

    /// <summary>Writes a string attribute, escaped; use it for enumeration tokens, names, identifiers and text.</summary>
    /// <param name="name">The attribute name, with its prefix when it has one (<c>r:id</c>).</param>
    /// <param name="value">The value.</param>
    /// <param name="omitWhen">The default of the attribute: when the value equals it, nothing is written (ordinal comparison); <see langword="null"/> to always write.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The element's start tag is closed, or the attribute breaks the schema order given for the element.</exception>
    public void WriteAttribute(string name, string value, string? omitWhen = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (omitWhen is not null && string.Equals(value, omitWhen, StringComparison.Ordinal))
        {
            CheckName(name);
            return;
        }

        Start(name);
        _writer.WriteString(value);
        _writer.WriteEndAttribute();
    }

    /// <summary>Writes an <c>xsd:boolean</c> or <c>ST_OnOff</c> attribute as <c>1</c> or <c>0</c> (SR-CORE-042).</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The value.</param>
    /// <param name="omitWhen">The default of the attribute, or <see langword="null"/> to always write.</param>
    public void WriteBoolean(string name, bool value, bool? omitWhen = null)
    {
        if (omitWhen == value)
        {
            CheckName(name);
            return;
        }

        Start(name);
        _writer.WriteString(value ? "1" : "0");
        _writer.WriteEndAttribute();
    }

    /// <summary>Writes an <c>xsd:int</c> attribute in invariant digits (FR-CORE-301).</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The value.</param>
    /// <param name="omitWhen">The default of the attribute, or <see langword="null"/> to always write.</param>
    public void WriteInt32(string name, int value, int? omitWhen = null)
    {
        if (omitWhen == value)
        {
            CheckName(name);
            return;
        }

        Start(name);
        _ = InvariantFormat.TryFormat(value, _buffer, out int written);
        _writer.WriteChars(_buffer, 0, written);
        _writer.WriteEndAttribute();
    }

    /// <summary>Writes an <c>xsd:long</c>, <c>xsd:unsignedInt</c> or <c>xsd:unsignedShort</c> attribute in invariant digits (FR-CORE-301).</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The value.</param>
    /// <param name="omitWhen">The default of the attribute, or <see langword="null"/> to always write.</param>
    public void WriteInt64(string name, long value, long? omitWhen = null)
    {
        if (omitWhen == value)
        {
            CheckName(name);
            return;
        }

        Start(name);
        _ = InvariantFormat.TryFormat(value, _buffer, out int written);
        _writer.WriteChars(_buffer, 0, written);
        _writer.WriteEndAttribute();
    }

    /// <summary>Writes a coordinate attribute (<c>ST_Coordinate</c> and its relatives) as an integer count of EMU, clamped to the type (FR-CORE-252, FR-CORE-254).</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The value.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="omitWhen">The default of the attribute, or <see langword="null"/> to always write.</param>
    public void WriteCoordinate(string name, Length value, CoordinateType type, Length? omitWhen = null)
    {
        if (omitWhen == value)
        {
            CheckName(name);
            return;
        }

        Start(name);
        _ = OoxmlValues.TryFormatCoordinate(value, type, _buffer, out int written, out bool clamped);
        _writer.WriteChars(_buffer, 0, written);
        _writer.WriteEndAttribute();
        if (clamped)
        {
            ReportClamped(name);
        }
    }

    /// <summary>Writes an angle attribute as an integer count of 1/60,000 degree, clamped or normalized to the type (FR-CORE-252).</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The value.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="omitWhen">The default of the attribute, or <see langword="null"/> to always write.</param>
    public void WriteAngle(string name, Angle value, AngleType type, Angle? omitWhen = null)
    {
        if (omitWhen == value)
        {
            CheckName(name);
            return;
        }

        Start(name);
        _ = OoxmlValues.TryFormatAngle(value, type, _buffer, out int written, out bool clamped);
        _writer.WriteChars(_buffer, 0, written);
        _writer.WriteEndAttribute();
        if (clamped)
        {
            ReportClamped(name);
        }
    }

    /// <summary>
    /// Writes a percentage attribute in the form of the conformance class: an integer count of 1/100,000 in Transitional and in the first edition, a percent string in Strict
    /// (FR-CORE-274, FR-CORE-275), clamped to the type (FR-CORE-273).
    /// </summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The value.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="omitWhen">The default of the attribute, or <see langword="null"/> to always write.</param>
    public void WritePercentage(string name, Ratio value, PercentageType type, Ratio? omitWhen = null)
    {
        if (omitWhen == value)
        {
            CheckName(name);
            return;
        }

        Start(name);
        _ = OoxmlValues.TryFormatPercentage(value, type, Syntax, _buffer, out int written, out bool clamped);
        _writer.WriteChars(_buffer, 0, written);
        _writer.WriteEndAttribute();
        if (clamped)
        {
            ReportClamped(name);
        }
    }

    /// <summary>Writes a six-digit colour attribute (<c>xsd:hexBinary</c> of length 3) in uppercase.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The colour.</param>
    public void WriteHexColor(string name, Rgb24 value)
    {
        Start(name);
        _ = OoxmlValues.TryFormatHexColorRgb(value, _buffer, out int written);
        _writer.WriteChars(_buffer, 0, written);
        _writer.WriteEndAttribute();
    }

    /// <summary>Writes an <c>ST_Guid</c> attribute, uppercase with braces.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The GUID.</param>
    public void WriteGuid(string name, Guid value)
    {
        Start(name);
        _ = OoxmlValues.TryFormatGuid(value, _buffer, out int written);
        _writer.WriteChars(_buffer, 0, written);
        _writer.WriteEndAttribute();
    }

    /// <summary>Releases the framework writer, which flushes what it holds; the stream stays open.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _writer.Dispose();
    }

    // ---- internals ---------------------------------------------------------------------------------------------------------------------

    private void Opened(string prefix, string localName, PptxAttributeOrder? attributes)
    {
        _path.Add(prefix.Length == 0 ? localName : prefix + ":" + localName);
        _order = attributes;
        _lastAttribute = -1;
        _inStartTag = true;
    }

    private void LeaveStartTag()
    {
        _inStartTag = false;
        _order = null;
    }

    private void Start(string name)
    {
        CheckName(name);
        int colon = name.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0)
        {
            _writer.WriteStartAttribute(name);
        }
        else
        {
            _writer.WriteStartAttribute(name.Substring(0, colon), name.Substring(colon + 1), null);
        }
    }

    // Checks the state and the schema order; an attribute that is left out for its default still has its place checked.
    private void CheckName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        ThrowIfDisposed();
        if (!_inStartTag)
        {
            throw new InvalidOperationException("An attribute can be written only into the start tag of the element that was started last.");
        }

        if (_order is null)
        {
            return;
        }

        int position = _order.IndexOf(name);
        if (position < 0)
        {
            throw new ArgumentException("The attribute " + name + " is not in the schema order given for " + _path[^1] + ".", nameof(name));
        }

        if (position <= _lastAttribute)
        {
            throw new InvalidOperationException("The attribute " + name + " of " + _path[^1] + " is repeated or out of schema order.");
        }

        _lastAttribute = position;
    }

    // One PS0420 for each part and element (FR-DIA-042): the key is the element, whatever the attribute.
    private void ReportClamped(string attribute)
    {
        string element = _path[^1];
        var location = new DiagnosticLocation(PartName: _partName, XmlPath: string.Join('/', _path) + "/@" + attribute);
        _scope.Diagnostics.Report(s_valueClamped, location, default, element);
    }

    private void ThrowIfNoRoot()
    {
        if (!_rootStarted)
        {
            throw new InvalidOperationException("The root element was not started.");
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
