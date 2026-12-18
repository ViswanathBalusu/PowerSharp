// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Unicode;
using PowerSharp.Export.Web.Html;

namespace PowerSharp.Export.Web.Templating;

/// <summary>The kinds of <see cref="WebValue"/>.</summary>
public enum WebValueKind
{
    /// <summary>No value: renders as nothing and is falsy.</summary>
    Null = 0,

    /// <summary>A text, escaped by its context when it is written.</summary>
    Text = 1,

    /// <summary>A finite number.</summary>
    Number = 2,

    /// <summary><see langword="true"/> or <see langword="false"/>.</summary>
    Boolean = 3,

    /// <summary>An ordered list of values, iterated by <c>{{#each}}</c>.</summary>
    Array = 4,

    /// <summary>Named members in the order in which they were given, reached with dot paths.</summary>
    [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Named after the JSON type 'object', as WebValue.Object of spec 30 section 3.6.")]
    Object = 5,

    /// <summary>Markup that <c>{{{path}}}</c> writes verbatim (<see cref="Templating.TrustedHtml"/>).</summary>
    TrustedHtml = 6,

    /// <summary>A JSON text, written as it is by the <c>json</c> helper.</summary>
    Json = 7,

    /// <summary>A file of the export (<see cref="WebOutputFile"/>), which the <c>resource</c> and <c>css</c> helpers write as a relative URL.</summary>
    Resource = 8,
}

/// <summary>
/// A value of the model that templates render (spec 30 sections 3.6 and 6.9, FR-WEB-204, FR-WEB-205): a text, a number, a Boolean, an array, an
/// object, trusted HTML or a JSON text, or <see cref="Null"/>. Values are immutable trees built bottom-up, so they hold no cycles; the template engine
/// reads them through this type only and never through reflection.
/// </summary>
/// <remarks>
/// <para>
/// <b>Truthiness</b> (spec 30 section 6.9): <see cref="Null"/>, <see langword="false"/>, the empty text, the number 0 and the empty array are falsy;
/// empty trusted HTML is falsy too, as it is an empty text. Every other value, including an empty object, every JSON text and every resource, is truthy.
/// </para>
/// <para>
/// <b>Text form.</b> A number is written in its shortest round-trip form with the invariant culture (<c>3</c>, <c>0.1</c>, <c>1E+21</c>); a Boolean as
/// <c>true</c> or <c>false</c>. Arrays, objects and resources have no text form: a resource is written by the <c>resource</c> and <c>css</c> helpers, and
/// by the <c>json</c> helper as the JSON string of its URL relative to the file being rendered.
/// </para>
/// </remarks>
public sealed class WebValue
{
    private static readonly JsonReaderOptions s_jsonOptions = new() { MaxDepth = 256 };

    private readonly string? _text;

    private readonly double _number;

    private readonly WebValue[]? _items;

    private readonly KeyValuePair<string, WebValue>[]? _members;

    private readonly Dictionary<string, WebValue>? _index;

    private readonly TrustedHtml? _html;

    private readonly byte[]? _utf8Json;

    private readonly WebOutputFile? _file;

    private WebValue(WebValueKind kind, string? text = null, double number = 0, WebValue[]? items = null, KeyValuePair<string, WebValue>[]? members = null, Dictionary<string, WebValue>? index = null, TrustedHtml? html = null, byte[]? utf8Json = null, WebOutputFile? file = null)
    {
        Kind = kind;
        _text = text;
        _number = number;
        _items = items;
        _members = members;
        _index = index;
        _html = html;
        _utf8Json = utf8Json;
        _file = file;
    }

    /// <summary>Gets the value that is no value.</summary>
    public static WebValue Null { get; } = new(WebValueKind.Null);

    /// <summary>Gets the Boolean <see langword="true"/>.</summary>
    public static WebValue True { get; } = new(WebValueKind.Boolean, number: 1);

    /// <summary>Gets the Boolean <see langword="false"/>.</summary>
    public static WebValue False { get; } = new(WebValueKind.Boolean, number: 0);

    /// <summary>Gets the kind of the value.</summary>
    public WebValueKind Kind { get; }

    /// <summary>Gets a value indicating whether the value is truthy for <c>{{#if}}</c>, <c>{{#with}}</c> and <c>{{^path}}</c> (see the remarks).</summary>
    public bool IsTruthy => Kind switch
    {
        WebValueKind.Null => false,
        WebValueKind.Text => _text!.Length > 0,
        WebValueKind.Number or WebValueKind.Boolean => _number != 0,
        WebValueKind.Array => _items!.Length > 0,
        WebValueKind.TrustedHtml => _html!.Html.Length > 0,
        _ => true,
    };

    /// <summary>Gets the items of an array; empty for every other kind.</summary>
    public IReadOnlyList<WebValue> Items => _items is null ? [] : new ReadOnlyCollection<WebValue>(_items);

    /// <summary>Gets the members of an object in the order in which they were given; empty for every other kind.</summary>
    public IReadOnlyList<KeyValuePair<string, WebValue>> Members => _members is null ? [] : new ReadOnlyCollection<KeyValuePair<string, WebValue>>(_members);

    /// <summary>Gets the UTF-8 JSON text of a <see cref="WebValueKind.Json"/> value as it was given; empty for every other kind.</summary>
    public ReadOnlyMemory<byte> Utf8Json => _utf8Json;

    // The number of items of an array, without the wrapper of Items.
    internal int ItemCount => _items?.Length ?? 0;

    // The number of members of an object.
    internal int MemberCount => _members?.Length ?? 0;

    // The JSON text of a Json value made safe for a script element (HtmlEscaper.HardenJson).
    internal string? HardenedJson => Kind == WebValueKind.Json ? _text : null;

    /// <summary>Makes a text value; <see langword="null"/> makes <see cref="Null"/>.</summary>
    /// <param name="value">The text.</param>
    /// <returns>The value.</returns>
    public static WebValue From(string? value)
    {
        return value is null ? Null : new WebValue(WebValueKind.Text, text: value);
    }

    /// <summary>Makes a number value.</summary>
    /// <param name="value">The number; it must be finite, because JSON, CSS and HTML have no common form for NaN and infinities.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite.</exception>
    public static WebValue From(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "A number of a web model must be finite.");
        }

        return new WebValue(WebValueKind.Number, number: value);
    }

    /// <summary>Makes a Boolean value.</summary>
    /// <param name="value">The Boolean.</param>
    /// <returns><see cref="True"/> or <see cref="False"/>.</returns>
    public static WebValue From(bool value)
    {
        return value ? True : False;
    }

    /// <summary>Makes an array. A <see langword="null"/> item is <see cref="Null"/>.</summary>
    /// <param name="items">The items, copied in order.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is <see langword="null"/>.</exception>
    public static WebValue Array(IEnumerable<WebValue?> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var list = new List<WebValue>();
        foreach (WebValue? item in items)
        {
            list.Add(item ?? Null);
        }

        return new WebValue(WebValueKind.Array, items: [.. list]);
    }

    /// <summary>Makes an object. A <see langword="null"/> member value is <see cref="Null"/>.</summary>
    /// <param name="members">The members, copied in order. Names are compared ordinally.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="members"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A name is <see langword="null"/> or occurs twice.</exception>
    [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "The factory is named Object by spec 30 section 3.6, after the JSON type 'object'.")]
    public static WebValue Object(IEnumerable<KeyValuePair<string, WebValue>> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        var list = new List<KeyValuePair<string, WebValue>>();
        var index = new Dictionary<string, WebValue>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, WebValue> member in members)
        {
            if (member.Key is null)
            {
                throw new ArgumentException("A member of a web model object has no name.", nameof(members));
            }

            // A caller without nullable annotations can pass a null value.
            WebValue? given = member.Value;
            WebValue value = given ?? Null;
            if (!index.TryAdd(member.Key, value))
            {
                throw new ArgumentException("A web model object has two members named '" + member.Key + "'.", nameof(members));
            }

            list.Add(new KeyValuePair<string, WebValue>(member.Key, value));
        }

        return new WebValue(WebValueKind.Object, members: [.. list], index: index);
    }

    /// <summary>Makes a trusted HTML value, which <c>{{{path}}}</c> writes verbatim.</summary>
    /// <param name="html">The markup. The caller is responsible for its safety (see <see cref="Templating.TrustedHtml"/>).</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> is <see langword="null"/>.</exception>
    public static WebValue Trusted(TrustedHtml html)
    {
        ArgumentNullException.ThrowIfNull(html);
        return new WebValue(WebValueKind.TrustedHtml, html: html);
    }

    /// <summary>
    /// Makes a JSON value, which the <c>json</c> helper writes as it is (with <c>&lt;</c>, <c>&gt;</c>, <c>&amp;</c>, U+2028 and U+2029 as <c>\u</c>
    /// escapes). The text must be one complete RFC 8259 JSON value in well-formed UTF-8, nested at most 256 deep, without a byte order mark or comments.
    /// </summary>
    /// <param name="utf8Json">The UTF-8 JSON text; it is copied.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">The text is not one valid JSON value in well-formed UTF-8.</exception>
    public static WebValue Json(ReadOnlyMemory<byte> utf8Json)
    {
        ReadOnlySpan<byte> span = utf8Json.Span;
        if (!Utf8.IsValid(span))
        {
            throw new ArgumentException("The JSON text is not well-formed UTF-8.", nameof(utf8Json));
        }

        try
        {
            var reader = new Utf8JsonReader(span, s_jsonOptions);
            if (!reader.Read())
            {
                throw new ArgumentException("The JSON text holds no value.", nameof(utf8Json));
            }

            reader.Skip();
            if (reader.Read())
            {
                throw new ArgumentException("The JSON text holds more than one value.", nameof(utf8Json));
            }
        }
        catch (JsonException exception)
        {
            throw new ArgumentException("The text is not valid JSON: " + exception.Message, nameof(utf8Json), exception);
        }

        byte[] copy = span.ToArray();
        string hardened = Encoding.UTF8.GetString(HtmlEscaper.HardenJsonUtf8(copy));
        return new WebValue(WebValueKind.Json, text: hardened, utf8Json: copy);
    }

    /// <summary>
    /// Makes a resource value: it stands for a file of the export, and the <c>resource</c> and <c>css</c> helpers write the URL of that file relative to the
    /// file being rendered (FR-WEB-208). The file must be registered in the <see cref="WebOutput"/> of the pipeline that renders the value; for any other
    /// file the helpers find no path, as for an unbound model object.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>A new value; two calls give two values, which stand for the same file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="file"/> is <see langword="null"/>.</exception>
    public static WebValue Resource(WebOutputFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return new WebValue(WebValueKind.Resource, file: file);
    }

    /// <summary>Gets the file of a <see cref="WebValueKind.Resource"/> value.</summary>
    /// <param name="file">The file, when the result is <see langword="true"/>; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the value is a resource.</returns>
    public bool TryGetResource([NotNullWhen(true)] out WebOutputFile? file)
    {
        file = _file;
        return Kind == WebValueKind.Resource;
    }

    /// <summary>Gets the text of a <see cref="WebValueKind.Text"/> value.</summary>
    /// <param name="value">The text, when the result is <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the value is a text.</returns>
    public bool TryGetText(out string value)
    {
        value = Kind == WebValueKind.Text ? _text! : string.Empty;
        return Kind == WebValueKind.Text;
    }

    /// <summary>Gets the number of a <see cref="WebValueKind.Number"/> value.</summary>
    /// <param name="value">The number, when the result is <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the value is a number.</returns>
    public bool TryGetNumber(out double value)
    {
        value = Kind == WebValueKind.Number ? _number : 0;
        return Kind == WebValueKind.Number;
    }

    /// <summary>Gets the Boolean of a <see cref="WebValueKind.Boolean"/> value.</summary>
    /// <param name="value">The Boolean, when the result is <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the value is a Boolean.</returns>
    public bool TryGetBoolean(out bool value)
    {
        value = Kind == WebValueKind.Boolean && _number != 0;
        return Kind == WebValueKind.Boolean;
    }

    /// <summary>Gets the markup of a <see cref="WebValueKind.TrustedHtml"/> value.</summary>
    /// <param name="value">The markup, when the result is <see langword="true"/>; otherwise <see cref="Templating.TrustedHtml.Empty"/>.</param>
    /// <returns><see langword="true"/> when the value is trusted HTML.</returns>
    public bool TryGetTrustedHtml(out TrustedHtml value)
    {
        value = _html ?? Templating.TrustedHtml.Empty;
        return Kind == WebValueKind.TrustedHtml;
    }

    /// <summary>Gets a member of an object.</summary>
    /// <param name="name">The member name, compared ordinally.</param>
    /// <param name="value">The member value, when the result is <see langword="true"/>; otherwise <see cref="Null"/>.</param>
    /// <returns><see langword="true"/> when the value is an object with that member.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public bool TryGetMember(string name, out WebValue value)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (_index is not null && _index.TryGetValue(name, out WebValue? found))
        {
            value = found;
            return true;
        }

        value = Null;
        return false;
    }

    // The item of an array at an index that is known to be in range.
    internal WebValue ItemAt(int index)
    {
        return _items![index];
    }

    // The member of an object at a position that is known to be in range.
    internal KeyValuePair<string, WebValue> MemberAt(int index)
    {
        return _members![index];
    }

    // The text form of a scalar (see the remarks of the class), or null for an array and an object.
    internal string? ScalarText()
    {
        return Kind switch
        {
            WebValueKind.Null => string.Empty,
            WebValueKind.Text or WebValueKind.Json => _text,
            WebValueKind.Number => FormatNumber(_number),
            WebValueKind.Boolean => _number != 0 ? "true" : "false",
            WebValueKind.TrustedHtml => _html!.Html,
            _ => null,
        };
    }

    // The shortest text that reads back as the same double, in the invariant culture; valid as a JSON number and as a CSS number.
    internal static string FormatNumber(double value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }
}
