// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>
/// Records markup so that it can be written later (spec 29 FR-SVG-013): the body of one page, which is produced before the definitions it
/// uses are known and must follow them in the file, and the content of one definition, which is compared with the others before it is
/// written.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is recorded.</b> The buffer has the calls of <see cref="SvgXmlWriter" /> (start tag, attributes, text, end tag) and keeps each as an
/// operation with its text already formatted: a coordinate with the <c>CoordinateDecimals</c> of the buffer, a matrix with six decimals. The
/// elements are not built in memory and nothing is escaped yet. <see cref="ReplayTo"/> makes the same calls on a writer, which escapes, removes
/// the characters that XML 1.0 does not allow (reporting them once, at the writer) and writes; the bytes are those of writing to the writer
/// directly. Recording is bounded by the page: the buffer holds one page and nothing else, and <see cref="Length"/> tells how much it holds
/// so that the page emitter can apply the output limit (PS2915).
/// </para>
/// <para>
/// <b>Structure.</b> Names are checked when they are recorded (a mistake of the exporter is found where it is made and not when the page is
/// replayed), attributes follow a start tag directly, and <see cref="EndElement"/> ends the innermost open element. A buffer with a single root element
/// and no open element is <see cref="IsSingleElement"/>, which is what a definition is. <see cref="Seal"/> ends recording, after which the buffer
/// compares structurally (<see cref="StructurallyEquals"/>): two buffers are equal when their operations are, text for text, which is when they write the same bytes.
/// </para>
/// <para>The buffer is not thread-safe.</para>
/// </remarks>
internal sealed class SvgPageBuffer
{
    private enum OperationKind : byte
    {
        Start,
        StartWithNamespace,
        Attribute,
        Text,
        End,
    }

    private readonly struct Operation(OperationKind kind, string first, string? second) : IEquatable<Operation>
    {
        public OperationKind Kind { get; } = kind;

        // The name of an element or attribute, or the text.
        public string First { get; } = first;

        // The value of an attribute, or the namespace of a start tag.
        public string? Second { get; } = second;

        public bool Equals(Operation other)
        {
            return Kind == other.Kind
                && string.Equals(First, other.First, StringComparison.Ordinal)
                && string.Equals(Second, other.Second, StringComparison.Ordinal);
        }

        public override bool Equals(object? obj)
        {
            return obj is Operation other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine((int)Kind, First, Second);
        }
    }

    private readonly List<Operation> _operations = [];

    private readonly int _coordinateDecimals;

    private int _depth;

    private int _roots;

    private bool _startTagOpen;

    private bool _sealed;

    private long _length;

    private int _hash;

    /// <summary>Initializes an empty buffer.</summary>
    /// <param name="coordinateDecimals">The number of fractional digits of coordinates, 0 to 6; that of the writer that the buffer is replayed to (FR-SVG-018).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="coordinateDecimals"/> is outside 0 to 6.</exception>
    public SvgPageBuffer(int coordinateDecimals = 3)
    {
        if (coordinateDecimals is < 0 or > SvgXmlWriter.MaxCoordinateDecimals)
        {
            throw new ArgumentOutOfRangeException(nameof(coordinateDecimals), "The number of coordinate decimals is 0 to 6.");
        }

        _coordinateDecimals = coordinateDecimals;
    }

    /// <summary>Gets the number of fractional digits of coordinates.</summary>
    public int CoordinateDecimals => _coordinateDecimals;

    /// <summary>Gets the number of elements that are open.</summary>
    public int Depth => _depth;

    /// <summary>Gets the number of recorded operations.</summary>
    public int OperationCount => _operations.Count;

    /// <summary>Gets the number of characters that the operations hold (names, values and text, before escaping): a measure of the size of the page.</summary>
    public long Length => _length;

    /// <summary>Gets a value that says whether recording has ended (<see cref="Seal"/>).</summary>
    public bool IsSealed => _sealed;

    /// <summary>Gets a value that says whether the buffer holds exactly one root element, closed, and nothing outside it.</summary>
    public bool IsSingleElement => _depth == 0 && _roots == 1 && TopLevelCount() == 1;

    /// <summary>Starts an element; as <see cref="SvgXmlWriter.StartElement"/>.</summary>
    /// <param name="name">The name of the element.</param>
    /// <param name="defaultNamespace">The default namespace to declare on the element, or <see langword="null"/>.</param>
    /// <returns>This buffer.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not an XML name, or a namespace is given for a name with a prefix.</exception>
    /// <exception cref="InvalidOperationException">The buffer is sealed.</exception>
    public SvgPageBuffer StartElement(string name, string? defaultNamespace = null)
    {
        RequireOpen();
        RequireName(name, nameof(name));
        if (defaultNamespace is not null && name.Contains(':', StringComparison.Ordinal))
        {
            throw new ArgumentException("A default namespace belongs to an element without a prefix.", nameof(defaultNamespace));
        }

        Add(defaultNamespace is null ? OperationKind.Start : OperationKind.StartWithNamespace, name, defaultNamespace);
        if (_depth == 0)
        {
            _roots++;
        }

        _depth++;
        _startTagOpen = true;
        return this;
    }

    /// <summary>Records an attribute with a text value; as <see cref="SvgXmlWriter.Attribute(string, string)"/>.</summary>
    /// <param name="name">The name of the attribute.</param>
    /// <param name="value">The value, not yet escaped.</param>
    /// <returns>This buffer.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not an XML name, or is <c>xmlns</c>.</exception>
    /// <exception cref="InvalidOperationException">The buffer is sealed, or no start tag is open.</exception>
    public SvgPageBuffer Attribute(string name, string value)
    {
        RequireOpen();
        ArgumentNullException.ThrowIfNull(value);
        RequireName(name, nameof(name));
        if (name == "xmlns")
        {
            throw new ArgumentException("The default namespace is declared with StartElement.", nameof(name));
        }

        if (!_startTagOpen)
        {
            throw new InvalidOperationException("An attribute follows a start tag.");
        }

        Add(OperationKind.Attribute, name, value);
        return this;
    }

    /// <summary>Records an attribute with a coordinate as value, formatted with <see cref="CoordinateDecimals"/> fractional digits (FR-SVG-018).</summary>
    /// <param name="name">The name of the attribute.</param>
    /// <param name="value">The value; finite.</param>
    /// <returns>This buffer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not finite.</exception>
    public SvgPageBuffer Attribute(string name, double value)
    {
        return Attribute(name, SvgNumberFormat.Format(value, _coordinateDecimals));
    }

    /// <summary>Records an attribute with an integer as value.</summary>
    /// <param name="name">The name of the attribute.</param>
    /// <param name="value">The value.</param>
    /// <returns>This buffer.</returns>
    public SvgPageBuffer Attribute(string name, int value)
    {
        return Attribute(name, value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Records an attribute that holds a matrix, with six fractional digits per entry (FR-SVG-018).</summary>
    /// <param name="name">The name of the attribute.</param>
    /// <param name="a">The entry a.</param>
    /// <param name="b">The entry b.</param>
    /// <param name="c">The entry c.</param>
    /// <param name="d">The entry d.</param>
    /// <param name="e">The entry e.</param>
    /// <param name="f">The entry f.</param>
    /// <returns>This buffer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An entry is not finite.</exception>
    public SvgPageBuffer AttributeMatrix(string name, double a, double b, double c, double d, double e, double f)
    {
        return Attribute(name, SvgNumberFormat.FormatMatrix(a, b, c, d, e, f));
    }

    /// <summary>Records text, not yet escaped.</summary>
    /// <param name="text">The text.</param>
    /// <returns>This buffer.</returns>
    /// <exception cref="InvalidOperationException">The buffer is sealed.</exception>
    public SvgPageBuffer Text(string text)
    {
        RequireOpen();
        ArgumentNullException.ThrowIfNull(text);
        Add(OperationKind.Text, text, null);
        _startTagOpen = false;
        return this;
    }

    /// <summary>Ends the innermost open element.</summary>
    /// <returns>This buffer.</returns>
    /// <exception cref="InvalidOperationException">The buffer is sealed, or no element is open.</exception>
    public SvgPageBuffer EndElement()
    {
        RequireOpen();
        if (_depth == 0)
        {
            throw new InvalidOperationException("No element is open.");
        }

        Add(OperationKind.End, string.Empty, null);
        _depth--;
        _startTagOpen = false;
        return this;
    }

    /// <summary>Ends recording. The operations are then fixed, which is what makes <see cref="StructurallyEquals"/> and <see cref="GetStructuralHashCode"/> stable.</summary>
    /// <returns>This buffer.</returns>
    /// <exception cref="InvalidOperationException">An element is still open.</exception>
    public SvgPageBuffer Seal()
    {
        if (_sealed)
        {
            return this;
        }

        if (_depth != 0)
        {
            throw new InvalidOperationException("Elements are still open.");
        }

        HashCode hash = default;
        foreach (Operation operation in _operations)
        {
            hash.Add(operation);
        }

        _hash = hash.ToHashCode();
        _sealed = true;
        return this;
    }

    /// <summary>Makes the recorded calls on a writer.</summary>
    /// <param name="writer">The writer; the content is written where the writer is.</param>
    /// <param name="rootId">
    /// An <c>id</c> to write as the first attribute of the first element, or <see langword="null"/> to write the buffer as it is. The
    /// buffer then must be a <see cref="IsSingleElement">single element</see> without an <c>id</c> of its own: this is how a definition gets its generated ID.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">An element is still open in the buffer, or <paramref name="rootId"/> is given for a buffer that is not a single element.</exception>
    /// <exception cref="ArgumentException">The writer refuses a prefix that no open element declares.</exception>
    public void ReplayTo(SvgXmlWriter writer, string? rootId = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (_depth != 0)
        {
            throw new InvalidOperationException("Elements are still open.");
        }

        if (rootId is not null && !IsSingleElement)
        {
            throw new InvalidOperationException("An id can be given to a buffer with one root element only.");
        }

        bool idPending = rootId is not null;
        foreach (Operation operation in _operations)
        {
            switch (operation.Kind)
            {
                case OperationKind.Start:
                    _ = writer.StartElement(operation.First);
                    break;
                case OperationKind.StartWithNamespace:
                    _ = writer.StartElement(operation.First, operation.Second);
                    break;
                case OperationKind.Attribute:
                    _ = writer.Attribute(operation.First, operation.Second!);
                    break;
                case OperationKind.Text:
                    _ = writer.Text(operation.First);
                    break;
                default:
                    _ = writer.EndElement();
                    break;
            }

            if (idPending && operation.Kind is OperationKind.Start or OperationKind.StartWithNamespace)
            {
                _ = writer.Attribute("id", rootId!);
                idPending = false;
            }
        }
    }

    /// <summary>Records the calls of this buffer on another buffer, after the calls that it holds, inside the element that is open there (the content of a mask is written on its own, then put inside the mask).</summary>
    /// <param name="target">The buffer that receives the calls; open. Its start tag, if one is open, takes the first element of this buffer as a child, as when the element is started there.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">An element is still open in this buffer, or <paramref name="target"/> is sealed.</exception>
    public void AppendTo(SvgPageBuffer target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (_depth != 0)
        {
            throw new InvalidOperationException("Elements are still open.");
        }

        foreach (Operation operation in _operations)
        {
            switch (operation.Kind)
            {
                case OperationKind.Start:
                    _ = target.StartElement(operation.First);
                    break;
                case OperationKind.StartWithNamespace:
                    _ = target.StartElement(operation.First, operation.Second);
                    break;
                case OperationKind.Attribute:
                    _ = target.Attribute(operation.First, operation.Second!);
                    break;
                case OperationKind.Text:
                    _ = target.Text(operation.First);
                    break;
                default:
                    _ = target.EndElement();
                    break;
            }
        }
    }

    /// <summary>Gets a value that says whether the first element of the buffer has an attribute of that name.</summary>
    /// <param name="name">The name of the attribute.</param>
    /// <returns><see langword="true"/> when the start tag of the first element holds it.</returns>
    public bool RootHasAttribute(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        for (int i = 1; i < _operations.Count && _operations[i].Kind == OperationKind.Attribute; i++)
        {
            if (string.Equals(_operations[i].First, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Compares the recorded operations of two sealed buffers: the same calls with the same text, which write the same bytes (FR-SVG-032).</summary>
    /// <param name="left">The first buffer; sealed.</param>
    /// <param name="right">The second buffer; sealed.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    /// <exception cref="ArgumentNullException">A buffer is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A buffer is not sealed.</exception>
    public static bool StructurallyEquals(SvgPageBuffer left, SvgPageBuffer right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        left.RequireSealed();
        right.RequireSealed();
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left._hash != right._hash || left._operations.Count != right._operations.Count)
        {
            return false;
        }

        for (int i = 0; i < left._operations.Count; i++)
        {
            if (!left._operations[i].Equals(right._operations[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets a hash code of the recorded operations that agrees with <see cref="StructurallyEquals"/>. It is stable within a process only and is never written.</summary>
    /// <returns>The hash code.</returns>
    /// <exception cref="InvalidOperationException">The buffer is not sealed.</exception>
    public int GetStructuralHashCode()
    {
        RequireSealed();
        return _hash;
    }

    // The number of elements outside any other element: with a depth of zero and one root this is 1 unless text stands beside it.
    private int TopLevelCount()
    {
        int level = 0;
        int count = 0;
        foreach (Operation operation in _operations)
        {
            switch (operation.Kind)
            {
                case OperationKind.Start or OperationKind.StartWithNamespace:
                    if (level == 0)
                    {
                        count++;
                    }

                    level++;
                    break;
                case OperationKind.End:
                    level--;
                    break;
                case OperationKind.Text when level == 0:
                    count++;
                    break;
                default:
                    break;
            }
        }

        return count;
    }

    private void Add(OperationKind kind, string first, string? second)
    {
        _operations.Add(new Operation(kind, first, second));
        _length += first.Length + (second?.Length ?? 0);
    }

    private void RequireOpen()
    {
        if (_sealed)
        {
            throw new InvalidOperationException("The buffer is sealed.");
        }
    }

    private void RequireSealed()
    {
        if (!_sealed)
        {
            throw new InvalidOperationException("The buffer is not sealed.");
        }
    }

    // An XML name with at most one colon; the prefix must be declared by an element above when the buffer is replayed (the writer checks that).
    private static void RequireName(string name, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(name, parameterName);
        int colon = name.IndexOf(':', StringComparison.Ordinal);
        bool valid = colon < 0
            ? IsNcName(name)
            : IsNcName(name.AsSpan(0, colon)) && IsNcName(name.AsSpan(colon + 1));
        if (!valid)
        {
            throw new ArgumentException("'" + name + "' is not an XML name.", parameterName);
        }
    }

    private static bool IsNcName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty || !XmlConvert.IsStartNCNameChar(name[0]))
        {
            return false;
        }

        foreach (char c in name[1..])
        {
            if (!XmlConvert.IsNCNameChar(c))
            {
                return false;
            }
        }

        return true;
    }
}
