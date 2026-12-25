// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>The kind of an object that a content stream names in its resource dictionary (ISO 32000-2 section 7.8.3, Table 34).</summary>
internal enum PdfResourceKind
{
    /// <summary>A font, in <c>/Font</c>; names are <c>F1</c>, <c>F2</c> and so on.</summary>
    Font,

    /// <summary>An image XObject, in <c>/XObject</c>; names are <c>Im1</c>, <c>Im2</c> and so on.</summary>
    Image,

    /// <summary>A Form XObject, in <c>/XObject</c>; names are <c>X1</c>, <c>X2</c> and so on.</summary>
    Form,

    /// <summary>An external graphics state, in <c>/ExtGState</c>; names are <c>GS1</c>, <c>GS2</c> and so on.</summary>
    ExtGState,

    /// <summary>A shading, in <c>/Shading</c>; names are <c>Sh1</c>, <c>Sh2</c> and so on.</summary>
    Shading,

    /// <summary>A pattern, in <c>/Pattern</c>; names are <c>P1</c>, <c>P2</c> and so on.</summary>
    Pattern,

    /// <summary>A named color space, in <c>/ColorSpace</c>; names are <c>CS1</c>, <c>CS2</c> and so on.</summary>
    ColorSpace,

    /// <summary>A marked-content property list, in <c>/Properties</c>; names are <c>MC1</c>, <c>MC2</c> and so on.</summary>
    Properties,
}

/// <summary>
/// The resources of one page or one Form XObject (spec 27 section 3.5, FR-PDF-031, FR-PDF-037): it hands out the short names that the
/// content stream uses and writes a resource dictionary that lists exactly the resources that were asked for, in the order of their first
/// use, and never a <c>/ProcSet</c>.
/// </summary>
/// <remarks>
/// <para>
/// A name is a letter prefix and a counter: <c>F1</c> for the first font, <c>Im1</c> for the first image, <c>X1</c> for the first Form
/// XObject, <c>GS1</c>, <c>Sh1</c>, <c>P1</c>, <c>CS1</c> and <c>MC1</c>. Each kind counts on its own from 1, in the order of first use, so
/// the names depend on the content only (FR-PDF-007). Images and Form XObjects share the <c>/XObject</c> dictionary; their prefixes differ,
/// so the names stay unique within it. Asking again for the same object of the same kind returns the same name, so a resource is listed
/// once however often the stream uses it.
/// </para>
/// <para>
/// Resources are indirect objects, named by their object number; the caller writes them (or defers them, FR-PDF-040). A scope is for one
/// content stream and is not thread-safe. Once it is handed to the page tree or written into a Form XObject it must not change.
/// </para>
/// </remarks>
internal sealed class PdfResourceScope
{
    // The dictionaries in the order in which they are written; ISO 32000-2 Table 34 lists the same entries.
    private static readonly string[] s_dictionaryKeys = ["Font", "XObject", "ExtGState", "Shading", "Pattern", "ColorSpace", "Properties"];

    private static readonly string[] s_prefixes = ["F", "Im", "X", "GS", "Sh", "P", "CS", "MC"];

    // The first names of each kind. Every scope counts from 1, so these are nearly all names that a document has.
    private static readonly string[][] s_firstNames = CreateFirstNames(32);

    private readonly Dictionary<int, string>?[] _namesByObject = new Dictionary<int, string>?[s_dictionaryKeys.Length];
    private readonly List<KeyValuePair<string, int>>?[] _entries = new List<KeyValuePair<string, int>>?[s_dictionaryKeys.Length];
    private readonly int[] _counters = new int[s_prefixes.Length];

    /// <summary>Gets a value that tells whether no resource has been used, so that <see cref="Write"/> writes an empty dictionary.</summary>
    public bool IsEmpty
    {
        get
        {
            foreach (List<KeyValuePair<string, int>>? entries in _entries)
            {
                if (entries is { Count: > 0 })
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>Gets the number of resources of a kind that were used.</summary>
    /// <param name="kind">The kind of resource.</param>
    /// <returns>The count; images and Form XObjects are counted separately.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined value.</exception>
    public int GetCount(PdfResourceKind kind)
    {
        CheckKind(kind);
        return _counters[(int)kind];
    }

    /// <summary>Tells whether a resource has a name in this scope, without giving it one.</summary>
    /// <param name="kind">The kind of resource.</param>
    /// <param name="objectNumber">The object number of the resource.</param>
    /// <param name="name">Receives the name without the solidus, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when <see cref="Use"/> was called for the resource before.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined value.</exception>
    public bool TryGetName(PdfResourceKind kind, int objectNumber, out string? name)
    {
        CheckKind(kind);
        Dictionary<int, string>? names = _namesByObject[DictionaryOf(kind)];
        if (names is not null && names.TryGetValue(objectNumber, out string? found) && PrefixMatches(found, kind))
        {
            name = found;
            return true;
        }

        name = null;
        return false;
    }

    /// <summary>Gets the object number that a name of a kind stands for.</summary>
    public bool TryGetObject(PdfResourceKind kind, string name, out int objectNumber)
    {
        CheckKind(kind);
        foreach (KeyValuePair<string, int> entry in _entries[DictionaryOf(kind)] ?? [])
        {
            if (string.Equals(entry.Key, name, StringComparison.Ordinal))
            {
                objectNumber = entry.Value;
                return true;
            }
        }

        objectNumber = 0;
        return false;
    }

    /// <summary>Tells whether any resource of a kind that was used satisfies a condition, without giving any resource a name.</summary>
    /// <param name="kind">The kind of resource; images and Form XObjects are looked at separately although they share a dictionary.</param>
    /// <param name="predicate">Receives the object number of each resource of the kind, in the order of first use.</param>
    /// <returns><see langword="true"/> when <paramref name="predicate"/> returned <see langword="true"/> for a resource.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined value.</exception>
    public bool UsesAny(PdfResourceKind kind, Func<int, bool> predicate)
    {
        CheckKind(kind);
        ArgumentNullException.ThrowIfNull(predicate);
        List<KeyValuePair<string, int>>? entries = _entries[DictionaryOf(kind)];
        if (entries is null)
        {
            return false;
        }

        foreach (KeyValuePair<string, int> entry in entries)
        {
            if (PrefixMatches(entry.Key, kind) && predicate(entry.Value))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the name of a resource, giving it the next free one on its first use, and so lists the resource in the dictionary.</summary>
    /// <param name="kind">The kind of resource.</param>
    /// <param name="objectNumber">The object number of the resource, 1 or more; one object has one name per scope.</param>
    /// <returns>The name without the solidus, for example <c>F1</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined value, or <paramref name="objectNumber"/> is below 1.</exception>
    /// <exception cref="InvalidOperationException">The object is already listed in this scope under another kind that shares the dictionary.</exception>
    public string Use(PdfResourceKind kind, int objectNumber)
    {
        CheckKind(kind);
        ArgumentOutOfRangeException.ThrowIfLessThan(objectNumber, 1);

        int dictionary = DictionaryOf(kind);
        Dictionary<int, string> names = _namesByObject[dictionary] ??= [];
        if (names.TryGetValue(objectNumber, out string? existing))
        {
            if (!PrefixMatches(existing, kind))
            {
                throw new InvalidOperationException("Object " + objectNumber.ToString(CultureInfo.InvariantCulture) + " is listed as " + existing + " and cannot be a " + kind + " as well.");
            }

            return existing;
        }

        int number = ++_counters[(int)kind];
        string[] first = s_firstNames[(int)kind];
        string name = number <= first.Length ? first[number - 1] : Name(kind, number);
        names.Add(objectNumber, name);
        (_entries[dictionary] ??= []).Add(new KeyValuePair<string, int>(name, objectNumber));
        return name;
    }

    /// <summary>Writes the resource dictionary: <c>&lt;&lt;/Font&lt;&lt;/F1 5 0 R&gt;&gt;/XObject&lt;&lt;...&gt;&gt;&gt;&gt;</c>, with only the dictionaries that have entries.</summary>
    /// <param name="writer">The value writer; the dictionary is written as a value of whatever is open, for example the value of a page's <c>/Resources</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void Write(PdfValueWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.BeginDictionary();
        for (int dictionary = 0; dictionary < s_dictionaryKeys.Length; dictionary++)
        {
            List<KeyValuePair<string, int>>? entries = _entries[dictionary];
            if (entries is not { Count: > 0 })
            {
                continue;
            }

            writer.WriteName(s_dictionaryKeys[dictionary]);
            writer.BeginDictionary();
            foreach (KeyValuePair<string, int> entry in entries)
            {
                writer.WriteName(entry.Key);
                writer.WriteReference(entry.Value);
            }

            writer.EndDictionary();
        }

        writer.EndDictionary();
    }

    private static string Name(PdfResourceKind kind, int number)
    {
        return s_prefixes[(int)kind] + number.ToString(CultureInfo.InvariantCulture);
    }

    private static string[][] CreateFirstNames(int count)
    {
        string[][] names = new string[s_prefixes.Length][];
        for (int kind = 0; kind < names.Length; kind++)
        {
            names[kind] = new string[count];
            for (int i = 0; i < count; i++)
            {
                names[kind][i] = Name((PdfResourceKind)kind, i + 1);
            }
        }

        return names;
    }

    private static void CheckKind(PdfResourceKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The resource kind is not defined.");
        }
    }

    // Images and Form XObjects share /XObject.
    private static int DictionaryOf(PdfResourceKind kind)
    {
        return kind switch
        {
            PdfResourceKind.Font => 0,
            PdfResourceKind.Image or PdfResourceKind.Form => 1,
            PdfResourceKind.ExtGState => 2,
            PdfResourceKind.Shading => 3,
            PdfResourceKind.Pattern => 4,
            PdfResourceKind.ColorSpace => 5,
            _ => 6,
        };
    }

    // "Im3" belongs to the images and "X3" to the forms; "P1" and "Sh1" never clash because the prefixes are not prefixes of each other
    // within one dictionary.
    private static bool PrefixMatches(string name, PdfResourceKind kind)
    {
        return name.StartsWith(s_prefixes[(int)kind], StringComparison.Ordinal);
    }
}
