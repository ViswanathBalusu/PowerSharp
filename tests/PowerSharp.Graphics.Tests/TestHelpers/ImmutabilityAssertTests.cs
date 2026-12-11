// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using PowerSharp.Graphics.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.TestHelpers;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-DLS-001")]
public sealed class ImmutabilityAssertTests
{
    private static readonly string[] s_mutableSampleViolations =
    [
        "MutableSample._count is a field that is not readonly.",
        "MutableSample.Values is a public field of the mutable collection type Int32[].",
        "MutableSample.Name has a setter.",
        "MutableSample.Name has a backing field that is not readonly.",
        "MutableSample.Label has an init accessor.",
        "MutableSample.Items returns the mutable collection type List`1.",
        "MutableSample.Lookup returns the mutable collection type IDictionary`2.",
        "MutableBase._inherited is a field that is not readonly.",
    ];

    [TestMethod]
    public void ImmutableTypes_HaveNoViolations()
    {
        Assert.IsEmpty(ImmutabilityAssert.FindViolations(typeof(ImmutableSample)));
        Assert.IsEmpty(ImmutabilityAssert.FindViolations(typeof(ReadonlyStructSample)));
        Assert.IsEmpty(ImmutabilityAssert.FindViolations(typeof(PageKind)));
        ImmutabilityAssert.IsImmutable(typeof(ImmutableSample));
    }

    [TestMethod]
    public void MutableClass_ReportsEveryWayToChangeIt()
    {
        IReadOnlyList<string> violations = ImmutabilityAssert.FindViolations(typeof(MutableSample));

        CollectionAssert.AreEquivalent(
            s_mutableSampleViolations,
            new List<string>(violations));
    }

    [TestMethod]
    public void MutableStruct_IsReported()
    {
        IReadOnlyList<string> violations = ImmutabilityAssert.FindViolations(typeof(MutableStructSample));

        CollectionAssert.Contains(new List<string>(violations), "MutableStructSample is a struct that is not declared readonly.");
        CollectionAssert.Contains(new List<string>(violations), "MutableStructSample.Value is a field that is not readonly.");
        AssertFailedException error = Assert.ThrowsExactly<AssertFailedException>(() => ImmutabilityAssert.IsImmutable(typeof(MutableStructSample)));
        StringAssert.Contains(error.Message, "MutableStructSample is not immutable");
    }

    [TestMethod]
    [DataRow(typeof(int[]), true)]
    [DataRow(typeof(Span<int>), true)]
    [DataRow(typeof(Memory<int>), true)]
    [DataRow(typeof(List<int>), true)]
    [DataRow(typeof(IList<int>), true)]
    [DataRow(typeof(ICollection<int>), true)]
    [DataRow(typeof(ISet<int>), true)]
    [DataRow(typeof(HashSet<int>), true)]
    [DataRow(typeof(Dictionary<int, int>), true)]
    [DataRow(typeof(ReadOnlySpan<int>), false)]
    [DataRow(typeof(ReadOnlyMemory<int>), false)]
    [DataRow(typeof(IReadOnlyList<int>), false)]
    [DataRow(typeof(IEnumerable<int>), false)]
    [DataRow(typeof(ReadOnlyCollection<int>), false)]
    [DataRow(typeof(ReadOnlyDictionary<int, int>), false)]
    [DataRow(typeof(ImmutableArray<int>), false)]
    [DataRow(typeof(ImmutableList<int>), false)]
    [DataRow(typeof(string), false)]
    public void IsMutableCollection_ClassifiesCollectionTypes(Type type, bool expected)
    {
        Assert.AreEqual(expected, ImmutabilityAssert.IsMutableCollection(type), type.Name);
    }

    private sealed class ImmutableSample(int count, string name)
    {
        private readonly int[] _storage = new int[count];

        public string Name { get; } = name;

        public IReadOnlyList<int> Items => _storage;

        public ReadOnlySpan<int> Span => _storage;

        public ref readonly int First => ref _storage[0];
    }

    private readonly struct ReadonlyStructSample(int value)
    {
        public int Value { get; } = value;
    }

    private class MutableBase
    {
#pragma warning disable CS0169, IDE0044, IDE0051 // The sample field exists to be found by reflection.
        private int _inherited;
#pragma warning restore CS0169, IDE0044, IDE0051
    }

    private sealed class MutableSample : MutableBase
    {
#pragma warning disable CA1051, IDE0044, CS0169, IDE0051 // The sample fields exist to be found by reflection.
        public readonly int[] Values = [];
        private int _count;
#pragma warning restore CA1051, IDE0044, CS0169, IDE0051

        public string Name { get; set; } = string.Empty;

        public string Label { get; init; } = string.Empty;

        public List<int> Items { get; } = [];

        public IDictionary<string, int> Lookup { get; } = new Dictionary<string, int>();
    }

#pragma warning disable CA1051, CA1815, CS0649 // The sample struct exists to be found by reflection.
    private struct MutableStructSample
    {
        public int Value;
    }
#pragma warning restore CA1051, CA1815, CS0649
}
