// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace PowerSharp.AgentInterface.Views;

/// <summary>The kind of a <see cref="DeckViewValue"/>.</summary>
public enum DeckViewValueKind
{
    /// <summary>JSON <c>null</c>: the property exists and has no value, for example a chart title that does not show.</summary>
    Null = 0,

    /// <summary>A JSON <c>true</c> or <c>false</c>.</summary>
    Boolean = 1,

    /// <summary>A JSON integer, for example a length in EMU or an index.</summary>
    [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Named after the JSON Schema type 'integer' that the value is written as.")]
    Integer = 2,

    /// <summary>A finite JSON number, for example an angle in degrees.</summary>
    Number = 3,

    /// <summary>A string from a fixed vocabulary or computed by the library (a placeholder role, a preset name, a hex colour), never document text.</summary>
    Token = 4,

    /// <summary>A string taken from the document: untrusted content (spec 38 section 5.4).</summary>
    Text = 5,

    /// <summary>An element ref, written as its canonical string.</summary>
    Ref = 6,

    /// <summary>A JSON array of values.</summary>
    Array = 7,

    /// <summary>A JSON object with static member names (<see cref="DeckViewObject"/>).</summary>
    [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Named after the JSON Schema type 'object' that the value is written as.")]
    Object = 8,

    /// <summary>A child node with its own ref (<see cref="DeckViewNode"/>), made by the describe pipeline.</summary>
    Node = 9,
}

/// <summary>
/// One immutable value in a <see cref="DeckView"/>: <c>null</c>, a Boolean, a number, a token, document text, a ref, an array, an object or
/// a child node (spec 38 section 5.1).
/// </summary>
/// <remarks>
/// Document text and tokens are both JSON strings but stay distinct here, so that the prompt text can wrap document text in delimiters
/// and escape it (spec 38 section 5.4) and so that a <see cref="DeckViewFieldKind.Value"/> field can reject document text.
/// <see cref="ContainsDocumentText"/> tells whether a value holds document text anywhere outside child nodes. A value is safe to share
/// between threads.
/// </remarks>
[JsonConverter(typeof(DeckViewJsonContext.ValueConverter))]
public sealed class DeckViewValue
{
    private static readonly DeckViewValue s_true = new(DeckViewValueKind.Boolean, 1, 0, null, false);
    private static readonly DeckViewValue s_false = new(DeckViewValueKind.Boolean, 0, 0, null, false);

    private readonly long _integer;
    private readonly double _number;
    private readonly object? _payload;

    private DeckViewValue(DeckViewValueKind kind, long integer, double number, object? payload, bool containsDocumentText)
    {
        Kind = kind;
        _integer = integer;
        _number = number;
        _payload = payload;
        ContainsDocumentText = containsDocumentText;
    }

    /// <summary>Gets the JSON <c>null</c> value.</summary>
    public static DeckViewValue Null { get; } = new(DeckViewValueKind.Null, 0, 0, null, false);

    /// <summary>Gets the kind of the value.</summary>
    public DeckViewValueKind Kind { get; }

    /// <summary>
    /// Gets a value indicating whether the value is document text or an array or object that holds document text. Child nodes are not
    /// looked into: their fields carry their own values.
    /// </summary>
    public bool ContainsDocumentText { get; }

    /// <summary>
    /// Gets a value indicating whether the value is a node or an array or object that holds one. Contributors add nodes through
    /// <see cref="DeckViewNodeBuilder.AddChild(DeckViewField, object)"/> only, so the builder rejects such values in other fields.
    /// </summary>
    internal bool ContainsNode { get; private init; }

    /// <summary>Gets the compact text of the value in <c>ToPromptText()</c>, or <see langword="null"/> when the value is written as it is.</summary>
    internal string? PromptText { get; private init; }

    /// <summary>Returns a Boolean value.</summary>
    /// <param name="value">The Boolean.</param>
    /// <returns>The value.</returns>
    public static DeckViewValue FromBoolean(bool value)
    {
        return value ? s_true : s_false;
    }

    /// <summary>Returns an integer value.</summary>
    /// <param name="value">The integer.</param>
    /// <returns>The value.</returns>
    public static DeckViewValue FromInteger(long value)
    {
        return new DeckViewValue(DeckViewValueKind.Integer, value, 0, null, false);
    }

    /// <summary>Returns a number value. Negative zero is written as <c>0</c>, so equal numbers give equal JSON.</summary>
    /// <param name="value">The number, which must be finite.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite, which JSON cannot represent.</exception>
    public static DeckViewValue FromNumber(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "A DeckView number must be finite.");
        }

        return new DeckViewValue(DeckViewValueKind.Number, 0, value == 0 ? 0 : value, null, false);
    }

    /// <summary>
    /// Returns a token: a string from a fixed vocabulary or computed by the library, such as <c>ctrTitle</c>, <c>rect</c> or <c>#2F5597</c>.
    /// Use <see cref="FromText(string?)"/> for anything taken from the document.
    /// </summary>
    /// <param name="value">The token, or <see langword="null"/> for <see cref="Null"/>.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="value"/> is empty or contains a control character or a bidirectional formatting character; such strings are
    /// document text, not tokens.
    /// </exception>
    public static DeckViewValue FromToken(string? value)
    {
        if (value is null)
        {
            return Null;
        }

        if (value.Length == 0)
        {
            throw new ArgumentException("A DeckView token is not empty.", nameof(value));
        }

        foreach (char c in value)
        {
            if (char.IsControl(c) || IsBidiFormat(c))
            {
                throw new ArgumentException(
                    "A DeckView token contains no control or bidirectional formatting characters; write document text with FromText. Found U+"
                        + ((int)c).ToString("X4", System.Globalization.CultureInfo.InvariantCulture) + ".",
                    nameof(value));
            }
        }

        return new DeckViewValue(DeckViewValueKind.Token, 0, 0, value, false);
    }

    /// <summary>Returns document text: untrusted content that representations keep in data fields and escape (spec 38 section 5.4).</summary>
    /// <param name="value">The text as the document has it, or <see langword="null"/> for <see cref="Null"/>.</param>
    /// <returns>The value.</returns>
    public static DeckViewValue FromText(string? value)
    {
        return value is null ? Null : new DeckViewValue(DeckViewValueKind.Text, 0, 0, value, true);
    }

    /// <summary>Returns a ref, written as its canonical string.</summary>
    /// <param name="value">The ref, or <see langword="null"/> for <see cref="Null"/>.</param>
    /// <returns>The value.</returns>
    public static DeckViewValue FromRef(ElementRef? value)
    {
        return value is null ? Null : new DeckViewValue(DeckViewValueKind.Ref, 0, 0, value, false);
    }

    /// <summary>Returns an array of values in the given order.</summary>
    /// <param name="items">The items.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">An item is <see langword="null"/>; use <see cref="Null"/>.</exception>
    public static DeckViewValue FromArray(params ReadOnlySpan<DeckViewValue> items)
    {
        var copy = new DeckViewValue[items.Length];
        bool text = false;
        bool nodes = false;
        for (int i = 0; i < items.Length; i++)
        {
            DeckViewValue item = items[i] ?? throw new ArgumentException("A DeckView array item is never null; use DeckViewValue.Null.", nameof(items));
            text |= item.ContainsDocumentText;
            nodes |= item.ContainsNode;
            copy[i] = item;
        }

        return new DeckViewValue(DeckViewValueKind.Array, 0, 0, new ReadOnlyCollection<DeckViewValue>(copy), text) { ContainsNode = nodes };
    }

    /// <summary>Returns an array of values in the order of the sequence.</summary>
    /// <param name="items">The items.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An item is <see langword="null"/>; use <see cref="Null"/>.</exception>
    public static DeckViewValue FromArray(IEnumerable<DeckViewValue> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return FromArray([.. items]);
    }

    /// <summary>Returns an object value.</summary>
    /// <param name="value">The object, or <see langword="null"/> for <see cref="Null"/>.</param>
    /// <returns>The value.</returns>
    public static DeckViewValue FromObject(DeckViewObject? value)
    {
        return value is null
            ? Null
            : new DeckViewValue(DeckViewValueKind.Object, 0, 0, value, value.ContainsDocumentText) { ContainsNode = value.ContainsNode };
    }

    /// <summary>Returns the same value with the compact text that <c>ToPromptText()</c> writes for it (FR-CORE-327); JSON is not affected.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The value.</returns>
    internal DeckViewValue WithPromptText(string text)
    {
        return new DeckViewValue(Kind, _integer, _number, _payload, ContainsDocumentText) { ContainsNode = ContainsNode, PromptText = text };
    }

    /// <summary>Returns a child node value; only the describe pipeline makes nodes.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The value.</returns>
    internal static DeckViewValue FromNode(DeckViewNode node)
    {
        return new DeckViewValue(DeckViewValueKind.Node, 0, 0, node, false) { ContainsNode = true };
    }

    /// <summary>Returns the Boolean of a <see cref="DeckViewValueKind.Boolean"/> value.</summary>
    /// <returns>The Boolean.</returns>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public bool AsBoolean()
    {
        Expect(DeckViewValueKind.Boolean);
        return _integer != 0;
    }

    /// <summary>Returns the integer of an <see cref="DeckViewValueKind.Integer"/> value.</summary>
    /// <returns>The integer.</returns>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public long AsInteger()
    {
        Expect(DeckViewValueKind.Integer);
        return _integer;
    }

    /// <summary>Returns the number of a <see cref="DeckViewValueKind.Number"/> value.</summary>
    /// <returns>The number.</returns>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public double AsNumber()
    {
        Expect(DeckViewValueKind.Number);
        return _number;
    }

    /// <summary>Returns the string of a <see cref="DeckViewValueKind.Token"/> or <see cref="DeckViewValueKind.Text"/> value.</summary>
    /// <returns>The string.</returns>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public string AsString()
    {
        if (Kind is not (DeckViewValueKind.Token or DeckViewValueKind.Text))
        {
            throw WrongKind("Token or Text");
        }

        return (string)_payload!;
    }

    /// <summary>Returns the ref of a <see cref="DeckViewValueKind.Ref"/> value.</summary>
    /// <returns>The ref.</returns>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public ElementRef AsRef()
    {
        Expect(DeckViewValueKind.Ref);
        return (ElementRef)_payload!;
    }

    /// <summary>Returns the items of an <see cref="DeckViewValueKind.Array"/> value.</summary>
    /// <returns>The items, read-only.</returns>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public IReadOnlyList<DeckViewValue> AsArray()
    {
        Expect(DeckViewValueKind.Array);
        return (IReadOnlyList<DeckViewValue>)_payload!;
    }

    /// <summary>Returns the object of an <see cref="DeckViewValueKind.Object"/> value.</summary>
    /// <returns>The object.</returns>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public DeckViewObject AsObject()
    {
        Expect(DeckViewValueKind.Object);
        return (DeckViewObject)_payload!;
    }

    /// <summary>Returns the node of a <see cref="DeckViewValueKind.Node"/> value.</summary>
    /// <returns>The node.</returns>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public DeckViewNode AsNode()
    {
        Expect(DeckViewValueKind.Node);
        return (DeckViewNode)_payload!;
    }

    /// <summary>Returns the value as compact JSON, as <see cref="DeckView.ToJson"/> writes it.</summary>
    /// <returns>The JSON text.</returns>
    public override string ToString()
    {
        return DeckViewJsonContext.Write(this);
    }

    /// <summary>Tells whether a character is a bidirectional formatting character (U+061C, U+200E, U+200F, U+202A to U+202E, U+2066 to U+2069).</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for a bidirectional formatting character.</returns>
    internal static bool IsBidiFormat(char c)
    {
        return c is '\u061C' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');
    }

    /// <summary>
    /// Returns whether two values without nodes are built alike, so that they have the same JSON. The JSON of two values that are not can still be the same, for
    /// example of a text and a token.
    /// </summary>
    /// <param name="left">One value.</param>
    /// <param name="right">The other one.</param>
    /// <returns><see langword="true"/> when kind and content are the same.</returns>
    internal static bool IsSame(DeckViewValue left, DeckViewValue right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left.Kind != right.Kind || left._integer != right._integer || !left._number.Equals(right._number))
        {
            return false;
        }

        switch (left.Kind)
        {
            case DeckViewValueKind.Token or DeckViewValueKind.Text:
                return string.Equals((string)left._payload!, (string)right._payload!, StringComparison.Ordinal);
            case DeckViewValueKind.Ref:
                return ((ElementRef)left._payload!).Equals((ElementRef)right._payload!);
            case DeckViewValueKind.Array:
                IReadOnlyList<DeckViewValue> items = left.AsArray();
                IReadOnlyList<DeckViewValue> others = right.AsArray();
                if (items.Count != others.Count)
                {
                    return false;
                }

                for (int i = 0; i < items.Count; i++)
                {
                    if (!IsSame(items[i], others[i]))
                    {
                        return false;
                    }
                }

                return true;
            case DeckViewValueKind.Object:
                return left.AsObject().IsSame(right.AsObject());
            case DeckViewValueKind.Node:
                return false;
            default:
                return true;
        }
    }

    private void Expect(DeckViewValueKind kind)
    {
        if (Kind != kind)
        {
            throw WrongKind(kind.ToString());
        }
    }

    private InvalidOperationException WrongKind(string expected)
    {
        return new InvalidOperationException("The DeckView value is of kind " + Kind.ToString() + ", not " + expected + ".");
    }
}

/// <summary>
/// An immutable JSON object of a <see cref="DeckView"/> whose member names are static, for example <c>bounds</c> {x, y, width, height} or
/// <c>slideSize</c> {widthEmu, heightEmu} (spec 38 section 5.1).
/// </summary>
/// <remarks>
/// Member names follow the rule of <see cref="DeckViewField"/>: camelCase ASCII identifiers of at most 64 characters, unique within the
/// object, written in the given order. They must be literals of the contributor, never document content (spec 38 section 5.4); the rule
/// keeps document strings with spaces or punctuation out. <c>ref</c> is allowed here, for an object that points at another element.
/// </remarks>
[JsonConverter(typeof(DeckViewJsonContext.ObjectConverter))]
public sealed class DeckViewObject
{
    private readonly KeyValuePair<string, DeckViewValue>[] _members;

    /// <summary>Creates an object with members in the given order.</summary>
    /// <param name="members">The members.</param>
    /// <exception cref="ArgumentException">A name is invalid or repeated, or a value is <see langword="null"/>.</exception>
    public DeckViewObject(params ReadOnlySpan<KeyValuePair<string, DeckViewValue>> members)
    {
        _members = members.ToArray();
        for (int i = 0; i < _members.Length; i++)
        {
            (string name, DeckViewValue value) = (_members[i].Key, _members[i].Value);
            if (name is null || !DeckViewField.IsValidName(name))
            {
                throw new ArgumentException(
                    "A DeckView object member name is a camelCase ASCII identifier of 1 to 64 characters; found \""
                        + (name is null ? "null" : DeckViewField.Sanitize(name)) + "\".",
                    nameof(members));
            }

            if (value is null)
            {
                throw new ArgumentException("The DeckView object member \"" + name + "\" has no value; use DeckViewValue.Null.", nameof(members));
            }

            for (int j = 0; j < i; j++)
            {
                if (string.Equals(_members[j].Key, name, StringComparison.Ordinal))
                {
                    throw new ArgumentException("The DeckView object has the member \"" + name + "\" twice.", nameof(members));
                }
            }

            ContainsDocumentText |= value.ContainsDocumentText;
            ContainsNode |= value.ContainsNode;
        }
    }

    /// <summary>Creates an object with members in the order of the sequence.</summary>
    /// <param name="members">The members.</param>
    /// <exception cref="ArgumentNullException"><paramref name="members"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A name is invalid or repeated, or a value is <see langword="null"/>.</exception>
    public DeckViewObject(IEnumerable<KeyValuePair<string, DeckViewValue>> members)
        : this(ToSpan(members))
    {
    }

    /// <summary>Gets the members in writing order.</summary>
    public IReadOnlyList<KeyValuePair<string, DeckViewValue>> Members => field ??= new ReadOnlyCollection<KeyValuePair<string, DeckViewValue>>(_members);

    /// <summary>Gets a value indicating whether a member value holds document text.</summary>
    public bool ContainsDocumentText { get; }

    /// <summary>Gets a value indicating whether a member value holds a node.</summary>
    internal bool ContainsNode { get; }

    /// <summary>Gets the value of a member.</summary>
    /// <param name="name">The member name.</param>
    /// <returns>The value.</returns>
    /// <exception cref="KeyNotFoundException">The object has no such member.</exception>
    public DeckViewValue this[string name] => TryGetValue(name, out DeckViewValue? value)
        ? value
        : throw new KeyNotFoundException("The DeckView object has no member \"" + DeckViewField.Sanitize(name ?? string.Empty) + "\".");

    /// <summary>Looks up a member.</summary>
    /// <param name="name">The member name.</param>
    /// <param name="value">The value, or <see langword="null"/> when the object has no such member.</param>
    /// <returns><see langword="true"/> when the member exists.</returns>
    public bool TryGetValue(string name, [NotNullWhen(true)] out DeckViewValue? value)
    {
        foreach (KeyValuePair<string, DeckViewValue> member in _members)
        {
            if (string.Equals(member.Key, name, StringComparison.Ordinal))
            {
                value = member.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    /// <summary>Returns the object as compact JSON.</summary>
    /// <returns>The JSON text.</returns>
    public override string ToString()
    {
        return DeckViewJsonContext.Write(DeckViewValue.FromObject(this));
    }

    // The same names in the same order, with values that are the same.
    internal bool IsSame(DeckViewObject other)
    {
        if (_members.Length != other._members.Length)
        {
            return false;
        }

        for (int i = 0; i < _members.Length; i++)
        {
            if (!string.Equals(_members[i].Key, other._members[i].Key, StringComparison.Ordinal) || !DeckViewValue.IsSame(_members[i].Value, other._members[i].Value))
            {
                return false;
            }
        }

        return true;
    }

    private static ReadOnlySpan<KeyValuePair<string, DeckViewValue>> ToSpan(IEnumerable<KeyValuePair<string, DeckViewValue>> members)
    {
        ArgumentNullException.ThrowIfNull(members);

        // The constructor makes the one copy that the object keeps.
        return members is List<KeyValuePair<string, DeckViewValue>> list ? CollectionsMarshal.AsSpan(list) : System.Linq.Enumerable.ToArray(members);
    }
}
