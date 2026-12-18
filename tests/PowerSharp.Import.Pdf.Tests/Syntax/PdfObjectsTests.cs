// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Syntax;

/// <summary>
/// Tests of the object model (<see cref="PdfObject"/> and its kinds, <see cref="PdfDictionary"/>; T31.02.03, FR-IMP-025). Expected values are written out
/// from ISO 32000-2 section 7.3 and from the rule "last occurrence wins", not computed by the types under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-025")]
public sealed class PdfObjectsTests
{
    private static readonly PdfNameTable s_names = new();

    private static PdfName N(string text)
    {
        return s_names.InternDecoded(Encoding.UTF8.GetBytes(text));
    }

    private static KeyValuePair<PdfName, PdfObject> E(string key, PdfObject value)
    {
        return new KeyValuePair<PdfName, PdfObject>(N(key), value);
    }

    private static PdfDictionary Dict(params KeyValuePair<PdfName, PdfObject>[] entries)
    {
        return new PdfDictionary(entries);
    }

    private static PdfObject[] OneOfEachKind()
    {
        return
        [
            PdfNull.Instance,
            PdfBoolean.True,
            new PdfInteger(7),
            new PdfReal(2.5),
            PdfString.Create("abc"u8, isHex: false),
            N("Name"),
            PdfArray.Create([new PdfInteger(1)]),
            Dict(E("K", new PdfInteger(1))),
            new PdfStream(Dict(), 10, 20),
            new PdfReference(4, 0),
        ];
    }

    [TestMethod]
    public void EveryKindHasOneClassAndReportsItsKind()
    {
        PdfObjectKind[] expected =
        [
            PdfObjectKind.Null, PdfObjectKind.Boolean, PdfObjectKind.Integer, PdfObjectKind.Real, PdfObjectKind.String,
            PdfObjectKind.Name, PdfObjectKind.Array, PdfObjectKind.Dictionary, PdfObjectKind.Stream, PdfObjectKind.Reference,
        ];

        PdfObject[] objects = OneOfEachKind();

        Assert.AreEqual(expected.Length, objects.Length);
        for (int i = 0; i < objects.Length; i++)
        {
            Assert.AreEqual(expected[i], objects[i].Kind);
        }

        Assert.AreEqual(objects.Length, objects.Select(o => o.GetType()).Distinct().Count());
        Assert.IsTrue(PdfNull.Instance.IsNull);
        Assert.IsFalse(PdfBoolean.True.IsNull);
        Assert.AreSame(PdfBoolean.True, PdfBoolean.Of(true));
        Assert.AreSame(PdfBoolean.False, PdfBoolean.Of(false));
    }

    [TestMethod]
    public void TypedAccessorsReturnTheValueOfTheirKindAndNullForEveryOtherKind()
    {
        PdfObject[] objects = OneOfEachKind();

        // Rows are the kinds in the order of OneOfEachKind; each column is one accessor and the kinds it accepts.
        var accepts = new Dictionary<string, (Func<PdfObject, bool> Get, int[] Kinds)>
        {
            ["boolean"] = (o => o.AsBoolean().HasValue, [1]),
            ["integer"] = (o => o.AsInteger().HasValue, [2]),
            ["number"] = (o => o.AsNumber().HasValue, [2, 3]),
            ["string"] = (o => o.AsString() is not null, [4]),
            ["name"] = (o => o.AsName() is not null, [5]),
            ["array"] = (o => o.AsArray() is not null, [6]),
            ["dictionary"] = (o => o.AsDictionary() is not null, [7]),
            ["stream"] = (o => o.AsStream() is not null, [8]),
            ["reference"] = (o => o.AsReference() is not null, [9]),
        };

        foreach (KeyValuePair<string, (Func<PdfObject, bool> Get, int[] Kinds)> accessor in accepts)
        {
            for (int i = 0; i < objects.Length; i++)
            {
                Assert.AreEqual(accessor.Value.Kinds.Contains(i), accessor.Value.Get(objects[i]), $"{accessor.Key} on kind index {i}");
            }
        }

        Assert.AreEqual(true, PdfBoolean.True.AsBoolean());
        Assert.AreEqual(false, PdfBoolean.False.AsBoolean());
        Assert.AreEqual(7L, objects[2].AsInteger());
        Assert.AreEqual(7.0, objects[2].AsNumber());
        Assert.AreEqual(2.5, objects[3].AsNumber());
        Assert.IsNull(objects[3].AsInteger(), "A real is not an integer even when it has an integer value.");
        Assert.IsNull(new PdfReal(3.0).AsInteger());
        Assert.AreSame(objects[4], objects[4].AsString());
        Assert.AreSame(objects[5], objects[5].AsName());
        Assert.AreSame(objects[6], objects[6].AsArray());
        Assert.AreSame(objects[7], objects[7].AsDictionary());
        Assert.AreSame(objects[8], objects[8].AsStream());
        Assert.AreSame(objects[9], objects[9].AsReference());
    }

    [TestMethod]
    public void AStreamIsNotADictionaryButHasOne()
    {
        PdfDictionary inner = Dict(E("Length", new PdfInteger(20)));
        var stream = new PdfStream(inner, 100, 20);

        Assert.IsNull(stream.AsDictionary());
        Assert.AreSame(inner, stream.Dictionary);
        Assert.AreEqual(100L, stream.DataOffset);
        Assert.AreEqual(20L, stream.DataLength);
        Assert.AreEqual(0L, new PdfStream(inner, 0, 0).DataLength);
    }

    [TestMethod]
    public void StreamRangesThatCannotBeInTheFileAreRejected()
    {
        PdfDictionary d = Dict();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfStream(d, -1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfStream(d, 0, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfStream(d, long.MaxValue, 1));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PdfStream(null!, 0, 0));
        _ = new PdfStream(d, long.MaxValue - 5, 5);
    }

    [TestMethod]
    public void StringsKeepBytesAndTheHexFlagAndTakeACopy()
    {
        byte[] source = [0x41, 0x00, 0xFF];
        var literal = PdfString.Create(source, isHex: false);
        var hex = PdfString.Create(source, isHex: true);
        source[0] = 0x42;

        Assert.IsFalse(literal.IsHex);
        Assert.IsTrue(hex.IsHex);
        Assert.AreEqual(3, literal.Length);
        CollectionAssert.AreEqual(new byte[] { 0x41, 0x00, 0xFF }, literal.Bytes.ToArray(), "Create copies, so later changes of the source are not seen.");
        Assert.IsTrue(literal.BytesEqual([0x41, 0x00, 0xFF]));
        Assert.IsTrue(hex.BytesEqual(literal.Bytes), "The hex flag is not part of the comparison.");
        Assert.IsFalse(literal.BytesEqual([0x41, 0x00]));

        byte[] copy = literal.ToArray();
        copy[1] = 9;
        Assert.AreEqual(0, literal.Bytes[1], "ToArray returns a copy.");

        Assert.AreEqual(0, PdfString.Create(default, isHex: true).Length);
        Assert.AreEqual("(string, 3 bytes)", literal.ToString(), "The text of a string never shows its bytes, which can be a secret.");
    }

    [TestMethod]
    public void AnOwnedArrayIsNotCopied()
    {
        byte[] owned = [1, 2];
        var taken = PdfString.FromOwnedArray(owned, isHex: false);
        Assert.IsTrue(taken.Memory.Span.Overlaps(owned.AsSpan()));

        PdfObject[] items = [new PdfInteger(1), new PdfInteger(2)];
        var array = PdfArray.FromOwnedArray(items);
        Assert.IsTrue(array.Items.Overlaps(items.AsSpan()));
        Assert.AreSame(PdfArray.Empty, PdfArray.FromOwnedArray([]));
    }

    [TestMethod]
    public void ArraysKeepOrderTakeACopyAndReadOutsideTheRangeAsNull()
    {
        PdfObject[] source = [new PdfInteger(10), new PdfReal(0.5), N("Fit"), PdfNull.Instance];
        var array = PdfArray.Create(source);
        source[0] = new PdfInteger(99);

        Assert.AreEqual(4, array.Count);
        Assert.AreEqual(10L, array[0]!.AsInteger());
        Assert.AreEqual(0.5, array[1]!.AsNumber());
        Assert.AreEqual("Fit", array[2]!.AsName()!.Text);
        Assert.AreEqual(PdfObjectKind.Null, array[3]!.Kind);
        Assert.IsNull(array[4]);
        Assert.IsNull(array[-1]);
        Assert.IsNull(array[int.MinValue]);
        Assert.AreEqual(4, array.Items.Length);

        Assert.AreSame(PdfArray.Empty, PdfArray.Create([]));
        Assert.AreEqual(0, PdfArray.Empty.Count);
        Assert.IsNull(PdfArray.Empty[0]);
        Assert.ThrowsExactly<ArgumentException>(() => PdfArray.Create([null!]));
        Assert.ThrowsExactly<ArgumentNullException>(() => PdfArray.FromOwnedArray(null!));
    }

    [TestMethod]
    public void ReferencesAreEqualWhenBothNumbersAre()
    {
        var a = new PdfReference(12, 0);
        var b = new PdfReference(12, 0);
        var c = new PdfReference(12, 1);
        var d = new PdfReference(13, 0);

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, c);
        Assert.AreNotEqual(a, d);
        Assert.IsFalse(a.Equals((PdfReference?)null));
        Assert.AreEqual("12 0 R", a.ToString());
        Assert.AreEqual(12, a.ObjectNumber);
        Assert.AreEqual(1, c.Generation);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfReference(-1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfReference(1, -1));

        var keys = new HashSet<PdfReference> { a, c, d };
        Assert.IsTrue(keys.Contains(b));
        Assert.AreEqual(3, keys.Count);
    }

    [TestMethod]
    public void NumbersAndNamesWriteInvariantText()
    {
        // The test host runs in invariant globalization mode, so a culture with a decimal comma cannot be set; the expected texts are the invariant ones.
        Assert.AreEqual("-1234567", new PdfInteger(-1234567).ToString());
        Assert.AreEqual("0.5", new PdfReal(0.5).ToString());
        Assert.AreEqual("null", PdfNull.Instance.ToString());
        Assert.AreEqual("true", PdfBoolean.True.ToString());
        Assert.AreEqual("false", PdfBoolean.False.ToString());
        Assert.AreEqual("/Type", N("Type").ToString());
        Assert.AreEqual("[2 elements]", PdfArray.Create([new PdfInteger(1), new PdfInteger(2)]).ToString());
        Assert.AreEqual("<<1 entries>>", Dict(E("A", new PdfInteger(1))).ToString());
    }
    [TestMethod]
    public void ADuplicateKeyResolvesToTheLastOccurrence()
    {
        PdfDictionary d = Dict(
            E("Type", N("Page")),
            E("Rotate", new PdfInteger(90)),
            E("Type", N("Pages")),
            E("Rotate", new PdfInteger(180)),
            E("Rotate", new PdfInteger(270)));

        Assert.AreEqual(2, d.Count);
        Assert.AreEqual("Pages", d.GetName(N("Type"))!.Text);
        Assert.AreEqual(270L, d.GetInteger(N("Rotate")));
        Assert.AreEqual(270L, d[N("Rotate")]!.AsInteger());

        // The order of the keys is that of the first occurrence.
        Assert.AreEqual("Type", d.Keys[0].Text);
        Assert.AreEqual("Rotate", d.Keys[1].Text);
        Assert.AreEqual(2, d.Values.Length);
        Assert.AreEqual("Pages", d.Values[0].AsName()!.Text);
    }

    [TestMethod]
    public void ADuplicateKeyMayChangeTheKindOfTheValue()
    {
        PdfDictionary d = Dict(E("Length", new PdfInteger(5)), E("Length", new PdfReference(8, 0)));

        Assert.IsNull(d.GetInteger(N("Length")), "The last occurrence is the reference, so the integer is gone.");
        Assert.AreEqual(8, d.GetReference(N("Length"))!.ObjectNumber);
    }

    [TestMethod]
    public void ANullValueIsAnAbsentEntryAfterTheLastOccurrenceWins()
    {
        PdfDictionary d = Dict(
            E("A", new PdfInteger(1)),
            E("A", PdfNull.Instance),
            E("B", PdfNull.Instance),
            E("B", new PdfInteger(2)),
            E("C", PdfNull.Instance));

        Assert.AreEqual(1, d.Count);
        Assert.IsFalse(d.ContainsKey(N("A")));
        Assert.IsNull(d.Get(N("A")));
        Assert.AreEqual(2L, d.GetInteger(N("B")));
        Assert.IsFalse(d.ContainsKey(N("C")));
        Assert.IsFalse(d.Values.ToArray().Any(v => v.IsNull));
    }

    [TestMethod]
    public void AReferenceValueStaysAReferenceAndIsNotFollowed()
    {
        PdfDictionary d = Dict(E("Parent", new PdfReference(3, 0)));

        Assert.AreEqual(PdfObjectKind.Reference, d.Get(N("Parent"))!.Kind);
        Assert.IsNull(d.GetDictionary(N("Parent")));
        Assert.IsNull(d.GetInteger(N("Parent")));
        Assert.AreEqual(new PdfReference(3, 0), d.GetReference(N("Parent")));
    }

    [TestMethod]
    public void TypedDictionaryAccessorsReturnNullForWrongKindsAndMissingKeys()
    {
        var array = PdfArray.Create([new PdfInteger(1)]);
        PdfDictionary inner = Dict();
        var stream = new PdfStream(Dict(), 0, 0);
        var text = PdfString.Create("hi"u8, isHex: true);
        PdfDictionary d = Dict(
            E("Bool", PdfBoolean.False),
            E("Int", new PdfInteger(-3)),
            E("Real", new PdfReal(1.25)),
            E("Str", text),
            E("Name", N("Value")),
            E("Arr", array),
            E("Dict", inner),
            E("Strm", stream),
            E("Ref", new PdfReference(1, 0)));

        Assert.AreEqual(false, d.GetBoolean(N("Bool")));
        Assert.AreEqual(-3L, d.GetInteger(N("Int")));
        Assert.AreEqual(-3.0, d.GetNumber(N("Int")));
        Assert.AreEqual(1.25, d.GetNumber(N("Real")));
        Assert.AreSame(text, d.GetString(N("Str")));
        Assert.AreSame(N("Value"), d.GetName(N("Name")));
        Assert.AreSame(array, d.GetArray(N("Arr")));
        Assert.AreSame(inner, d.GetDictionary(N("Dict")));
        Assert.AreSame(stream, d.GetStream(N("Strm")));
        Assert.AreEqual(new PdfReference(1, 0), d.GetReference(N("Ref")));

        Assert.IsNull(d.GetBoolean(N("Int")));
        Assert.IsNull(d.GetInteger(N("Real")));
        Assert.IsNull(d.GetNumber(N("Str")));
        Assert.IsNull(d.GetString(N("Name")));
        Assert.IsNull(d.GetName(N("Str")));
        Assert.IsNull(d.GetArray(N("Dict")));
        Assert.IsNull(d.GetDictionary(N("Strm")));
        Assert.IsNull(d.GetDictionary(N("Arr")));
        Assert.IsNull(d.GetStream(N("Dict")));
        Assert.IsNull(d.GetReference(N("Int")));

        Assert.IsNull(d.GetBoolean(N("Absent")));
        Assert.IsNull(d.GetInteger(N("Absent")));
        Assert.IsNull(d.GetName(N("Absent")));
        Assert.IsNull(d.Get(N("Absent")));
        Assert.ThrowsExactly<ArgumentNullException>(() => d.Get((PdfName)null!));
    }

    [TestMethod]
    public void KeysFromAnotherTableAndByteKeysFindTheSameEntry()
    {
        PdfDictionary d = Dict(E("Contents", new PdfInteger(5)));
        PdfName other = new PdfNameTable().InternDecoded("Contents"u8);

        Assert.AreNotSame(N("Contents"), other);
        Assert.AreEqual(5L, d.GetInteger(other));
        Assert.AreEqual(5L, d.Get("Contents"u8)!.AsInteger());
        Assert.IsTrue(d.ContainsKey("Contents"u8));
        Assert.IsFalse(d.ContainsKey("contents"u8), "Names are case sensitive.");
        Assert.IsNull(d.Get("Content"u8));
        Assert.IsNull(d.Get(default(ReadOnlySpan<byte>)));
    }

    [TestMethod]
    public void ALargeDictionaryUsesTheSameRulesAsASmallOne()
    {
        // 40 distinct keys, then every third key again with a new value, one of them with a null, and two null entries.
        var entries = new List<KeyValuePair<PdfName, PdfObject>>();
        for (int i = 0; i < 40; i++)
        {
            entries.Add(E("K" + i.ToString(CultureInfo.InvariantCulture), new PdfInteger(i)));
        }

        for (int i = 0; i < 40; i += 3)
        {
            entries.Add(E("K" + i.ToString(CultureInfo.InvariantCulture), new PdfInteger(1000 + i)));
        }

        entries.Add(E("K1", PdfNull.Instance));
        entries.Add(E("K2", PdfNull.Instance));
        entries.Add(E("Extra", PdfNull.Instance));

        var d = new PdfDictionary(entries.ToArray());

        // 40 keys, K1 and K2 gone through their null.
        Assert.AreEqual(38, d.Count);
        for (int i = 0; i < 40; i++)
        {
            string key = "K" + i.ToString(CultureInfo.InvariantCulture);
            if (i == 1 || i == 2)
            {
                Assert.IsNull(d.Get(N(key)), key);
                Assert.IsNull(d.Get(Encoding.ASCII.GetBytes(key)), key);
                continue;
            }

            long expected = i % 3 == 0 ? 1000 + i : i;
            Assert.AreEqual(expected, d.GetInteger(N(key)), key);
            Assert.AreEqual(expected, d.Get(Encoding.ASCII.GetBytes(key))!.AsInteger(), key);
        }

        Assert.IsFalse(d.ContainsKey(N("Extra")));
        Assert.IsFalse(d.ContainsKey(new PdfNameTable().InternDecoded("Absent"u8)));
        Assert.AreEqual(5L, new PdfDictionary(Enumerable.Range(0, 20).Select(i => E("N" + i.ToString(CultureInfo.InvariantCulture), new PdfInteger(i))).ToArray())
            .GetInteger(new PdfNameTable().InternDecoded("N5"u8)), "A key of another table finds the entry through the index too.");
    }

    [TestMethod]
    public void TheDictionaryOwnsItsEntries()
    {
        KeyValuePair<PdfName, PdfObject>[] entries = [E("A", new PdfInteger(1))];
        var d = new PdfDictionary(entries);
        entries[0] = E("B", new PdfInteger(3));

        Assert.AreEqual(1L, d.GetInteger(N("A")));
        Assert.IsFalse(d.ContainsKey(N("B")));
        Assert.AreEqual(0, PdfDictionary.Empty.Count);
        Assert.AreEqual(0, new PdfDictionary([]).Count);
        Assert.ThrowsExactly<ArgumentException>(() => new PdfDictionary([new KeyValuePair<PdfName, PdfObject>(N("A"), null!)]));
        Assert.ThrowsExactly<ArgumentException>(() => new PdfDictionary([new KeyValuePair<PdfName, PdfObject>(null!, new PdfInteger(1))]));
    }

    [TestMethod]
    public void TheTypesAreImmutable()
    {
        Type[] types =
        [
            typeof(PdfNull), typeof(PdfBoolean), typeof(PdfInteger), typeof(PdfReal), typeof(PdfString), typeof(PdfArray),
            typeof(PdfDictionary), typeof(PdfStream), typeof(PdfReference),
        ];

        const BindingFlags AllMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (Type type in types)
        {
            Assert.IsTrue(type.IsSealed, type.Name + " is sealed");
            foreach (FieldInfo field in type.GetFields(AllMembers))
            {
                Assert.IsTrue(field.IsInitOnly, $"{type.Name}.{field.Name} is readonly");
            }

            foreach (PropertyInfo property in type.GetProperties(AllMembers))
            {
                Assert.IsTrue(property.SetMethod is null, $"{type.Name}.{property.Name} has no setter");
            }
        }
    }

    [TestMethod]
    public void TheNameIsAnObjectOfTheModelAndInternedNamesAreTheSameObject()
    {
        PdfName a = s_names.Intern("Ty#70e"u8);
        PdfName b = N("Type");

        Assert.AreSame(b, a);
        Assert.AreEqual(PdfObjectKind.Name, a.Kind);
        Assert.AreSame(a, ((PdfObject)a).AsName());
    }
}
