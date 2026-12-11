// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using PowerSharp.Graphics.Resources;
using PowerSharp.Testing;
using TestResources = PowerSharp.Graphics.Resources.DisplayListResources<string, int, double, long, char, byte, short, bool>;

namespace PowerSharp.Graphics.Tests.Resources;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-DLS-003")]
[Requirement("IR-DLS-006")]
public sealed class DisplayListResourcesTests
{
    private static readonly string[] s_expectedFrozen = ["a", "b"];

    private static readonly Type[] s_idTypes =
    [
        typeof(PathId), typeof(PaintId), typeof(StrokeId), typeof(ImageId),
        typeof(GlyphRunId), typeof(SubListId), typeof(LinkId), typeof(TagId),
    ];

    private static TestResources Create()
    {
        return new TestResources(
            ResourceTable.Create<PathId, string>(["p0", "p1", "p2"]),
            ResourceTable.Create<PaintId, int>([10, 11]),
            ResourceTable.Create<StrokeId, double>([0.5]),
            ResourceTable.Create<ImageId, long>([100L, 200L, 300L, 400L]),
            ResourceTable.Create<GlyphRunId, char>(['a', 'b']),
            ResourceTable.Create<SubListId, byte>([7]),
            ResourceTable.Create<LinkId, short>([-5, -6, -7]),
            ResourceTable.Create<TagId, bool>([true, false]));
    }

    [TestMethod]
    public void IdTypes_AreReadonlyRecordStructsOverInt()
    {
        foreach (Type type in s_idTypes)
        {
            Assert.IsTrue(type.IsValueType, type.Name);
            Assert.IsTrue(type.GetCustomAttributes().Any(a => a.GetType().Name == "IsReadOnlyAttribute"), $"{type.Name} is readonly");
            Assert.IsNotNull(type.GetMethod("Deconstruct"), $"{type.Name} is a record struct");
            Assert.AreEqual(typeof(int), type.GetProperty("Index")!.PropertyType, type.Name);
            Assert.IsTrue(typeof(IResourceId).IsAssignableFrom(type), type.Name);
            Assert.AreEqual(1, type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Length, type.Name);
        }
    }

    [TestMethod]
    public void Ids_OfDifferentKinds_AreDistinctTypes()
    {
        Assert.AreEqual(s_idTypes.Length, s_idTypes.Distinct().Count());
        Assert.AreEqual(3, new PathId(3).Index);
        Assert.AreEqual(new PaintId(2), new PaintId(2));
        Assert.AreNotEqual(new PaintId(2), new PaintId(3));
        Assert.AreEqual(0, default(TagId).Index);
    }

    [TestMethod]
    public void Indexers_ResolveEachKindInItsOwnTable()
    {
        TestResources resources = Create();

        Assert.AreEqual("p2", resources[new PathId(2)]);
        Assert.AreEqual(11, resources[new PaintId(1)]);
        Assert.AreEqual(0.5, resources[new StrokeId(0)]);
        Assert.AreEqual(400L, resources[new ImageId(3)]);
        Assert.AreEqual('b', resources[new GlyphRunId(1)]);
        Assert.AreEqual((byte)7, resources[new SubListId(0)]);
        Assert.AreEqual((short)-7, resources[new LinkId(2)]);
        Assert.IsFalse(resources[new TagId(1)]);
    }

    [TestMethod]
    public void Counts_ReportEachTable()
    {
        TestResources resources = Create();

        Assert.AreEqual(3, resources.PathCount);
        Assert.AreEqual(2, resources.PaintCount);
        Assert.AreEqual(1, resources.StrokeCount);
        Assert.AreEqual(4, resources.ImageCount);
        Assert.AreEqual(2, resources.GlyphRunCount);
        Assert.AreEqual(1, resources.SubListCount);
        Assert.AreEqual(3, resources.LinkCount);
        Assert.AreEqual(2, resources.TagCount);
        Assert.AreEqual(3, resources.Paths.Count);
        Assert.AreEqual(4, resources.Images.Count);
    }

    [TestMethod]
    public void TryGet_ExistingIds_ReturnTheValue()
    {
        TestResources resources = Create();

        Assert.IsTrue(resources.TryGet(new PathId(1), out string? path));
        Assert.AreEqual("p1", path);
        Assert.IsTrue(resources.TryGet(new PaintId(0), out int paint));
        Assert.AreEqual(10, paint);
        Assert.IsTrue(resources.TryGet(new StrokeId(0), out double stroke));
        Assert.AreEqual(0.5, stroke);
        Assert.IsTrue(resources.TryGet(new ImageId(2), out long image));
        Assert.AreEqual(300L, image);
        Assert.IsTrue(resources.TryGet(new GlyphRunId(0), out char run));
        Assert.AreEqual('a', run);
        Assert.IsTrue(resources.TryGet(new SubListId(0), out byte subList));
        Assert.AreEqual((byte)7, subList);
        Assert.IsTrue(resources.TryGet(new LinkId(1), out short link));
        Assert.AreEqual((short)-6, link);
        Assert.IsTrue(resources.TryGet(new TagId(0), out bool tag));
        Assert.IsTrue(tag);
    }

    [TestMethod]
    public void TryGet_OutOfRangeIds_ReturnFalseAndDefault()
    {
        TestResources resources = Create();

        Assert.IsFalse(resources.TryGet(new PathId(3), out string? path));
        Assert.IsNull(path);
        Assert.IsFalse(resources.TryGet(new PaintId(-1), out int paint));
        Assert.AreEqual(0, paint);
        Assert.IsFalse(resources.TryGet(new StrokeId(1), out _));
        Assert.IsFalse(resources.TryGet(new ImageId(int.MaxValue), out _));
        Assert.IsFalse(resources.TryGet(new GlyphRunId(2), out _));
        Assert.IsFalse(resources.TryGet(new SubListId(int.MinValue), out _));
        Assert.IsFalse(resources.TryGet(new LinkId(3), out _));
        Assert.IsFalse(resources.TryGet(new TagId(2), out _));
    }

    [TestMethod]
    public void Indexers_OutOfRangeIds_ThrowArgumentOutOfRangeException()
    {
        TestResources resources = Create();

        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => resources[new PathId(3)]);
        StringAssert.Contains(exception.Message, "PathId");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => resources[new PathId(-1)]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => resources[new PaintId(2)]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => resources[new StrokeId(1)]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => resources[new ImageId(4)]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => resources[new GlyphRunId(2)]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => resources[new SubListId(1)]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => resources[new LinkId(3)]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => resources[new TagId(2)]);
    }

    [TestMethod]
    public void Empty_HasNoEntriesAndRejectsEveryId()
    {
        var empty = new TestResources(
            ResourceTable.Empty<PathId, string>(),
            ResourceTable.Empty<PaintId, int>(),
            ResourceTable.Empty<StrokeId, double>(),
            ResourceTable.Empty<ImageId, long>(),
            ResourceTable.Empty<GlyphRunId, char>(),
            ResourceTable.Empty<SubListId, byte>(),
            ResourceTable.Empty<LinkId, short>(),
            ResourceTable.Empty<TagId, bool>());

        Assert.AreEqual(0, empty.PathCount + empty.PaintCount + empty.StrokeCount + empty.ImageCount
            + empty.GlyphRunCount + empty.SubListCount + empty.LinkCount + empty.TagCount);
        Assert.IsFalse(empty.TryGet(new PathId(0), out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => empty[new PaintId(0)]);
        Assert.AreSame(ResourceTable.Empty<PathId, string>(), ResourceTable.Create<PathId, string>([]));
    }

    [TestMethod]
    public void Constructor_NullTable_ThrowsArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new TestResources(
            null!,
            ResourceTable.Empty<PaintId, int>(),
            ResourceTable.Empty<StrokeId, double>(),
            ResourceTable.Empty<ImageId, long>(),
            ResourceTable.Empty<GlyphRunId, char>(),
            ResourceTable.Empty<SubListId, byte>(),
            ResourceTable.Empty<LinkId, short>(),
            ResourceTable.Empty<TagId, bool>()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new TestResources(
            ResourceTable.Empty<PathId, string>(),
            ResourceTable.Empty<PaintId, int>(),
            ResourceTable.Empty<StrokeId, double>(),
            ResourceTable.Empty<ImageId, long>(),
            ResourceTable.Empty<GlyphRunId, char>(),
            ResourceTable.Empty<SubListId, byte>(),
            ResourceTable.Empty<LinkId, short>(),
            null!));
    }

    [TestMethod]
    public void Table_CreatedFromBuilderList_IsUnchangedWhenTheBuilderIsReused()
    {
        var builderPaths = new List<string> { "a", "b" };
        var frozen = ResourceTable.Create<PathId, string>(CollectionsMarshal.AsSpan(builderPaths));

        // The builder keeps working: it adds, overwrites and clears after Build().
        builderPaths.Add("c");
        builderPaths[0] = "changed";
        builderPaths.Clear();
        builderPaths.Add("next list");

        Assert.AreEqual(2, frozen.Count);
        Assert.AreEqual("a", frozen[new PathId(0)]);
        Assert.AreEqual("b", frozen[new PathId(1)]);
        CollectionAssert.AreEqual(s_expectedFrozen, frozen.AsSpan().ToArray());
    }

    [TestMethod]
    public void Table_CreatedFromArray_IsUnchangedWhenTheArrayIsMutated()
    {
        int[] source = [1, 2, 3];
        var frozen = ResourceTable.Create<PaintId, int>(source);

        source[1] = 99;

        Assert.AreEqual(2, frozen[new PaintId(1)]);
    }

    [TestMethod]
    public void Table_Contains_MatchesTryGet()
    {
        var table = ResourceTable.Create<ImageId, long>([5L, 6L]);

        Assert.IsTrue(table.Contains(new ImageId(0)));
        Assert.IsTrue(table.Contains(new ImageId(1)));
        Assert.IsFalse(table.Contains(new ImageId(2)));
        Assert.IsFalse(table.Contains(new ImageId(-1)));
    }

    [TestMethod]
    public void Resources_ReadFromEightThreads_GiveIdenticalResults()
    {
        TestResources resources = Create();
        string expected = Summarize(resources);

        string[] results = new string[8];
        Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            string last = string.Empty;
            for (int round = 0; round < 200; round++)
            {
                last = Summarize(resources);
            }

            results[i] = last;
        });

        foreach (string result in results)
        {
            Assert.AreEqual(expected, result);
        }
    }

    private static string Summarize(TestResources resources)
    {
        return string.Join(
            "|",
            resources.Paths.AsSpan().ToArray().Concat(resources.Paints.AsSpan().ToArray().Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                .Append(resources[new ImageId(3)].ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append(resources[new LinkId(2)].ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }
}
