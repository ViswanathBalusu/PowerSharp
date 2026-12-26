// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Caching;

/// <summary>Pages that come from a store instead of being built (T24.22.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-263")]
public sealed class MemoryRenderCacheTests
{
    [TestMethod]
    [Requirement("FR-SCN-513")]
    public void AnotherSession_TakesThePagesOfTheFirst()
    {
        using Presentation presentation = PersistentDeck.Create(4);
        var store = new MemoryRenderCacheStore();
        List<ScenePage> built = PersistentDeck.Build(presentation, store, out RenderCacheStage? first);
        List<ScenePage> taken = PersistentDeck.Build(presentation, store, out RenderCacheStage? second);
        Assert.AreEqual((4, 0), (first!.Builds, second!.Builds));
        Assert.AreEqual(4, second.Hits);
        PersistentDeck.AssertSame(PersistentDeck.Build(presentation), built);
        PersistentDeck.AssertSame(built, taken);
    }

    // The slides are in another order in the other file, with other identifiers.
    [TestMethod]
    public void AnotherPresentation_TakesThePagesWithItsOwnRefs()
    {
        using Presentation source = PersistentDeck.Create(3);
        using Presentation first = PersistentDeck.Reload(source);
        foreach (Slide slide in source.Slides)
        {
            slide.Shapes.Shapes[^1].Name = slide.Shapes.Shapes[^1].Name;
        }

        source.Masters[0].Shapes.Shapes.Remove(source.Masters[0].Shapes.Shapes[^1]);
        using Presentation plain = PersistentDeck.Reload(source);
        using Presentation moved = PersistentDeck.Reload(source);
        _ = moved.Slides.Add(moved.Layouts[0]);
        moved.Slides.Move(moved.Slides[^1], 0);
        Slide copy = moved.Slides.InsertClone(moved.Slides.Count, moved.Slides[1]);
        moved.Slides.Remove(moved.Slides[1]);
        Assert.AreNotEqual(ElementRefOf(plain.Slides[0]), ElementRefOf(copy));

        var store = new MemoryRenderCacheStore();
        _ = PersistentDeck.Build(first, store);
        _ = PersistentDeck.Build(plain, store);
        List<ScenePage> taken = PersistentDeck.Build(moved, store, out RenderCacheStage? stage);
        Assert.AreEqual(1, stage!.Builds, "Only the new slide is built.");
        PersistentDeck.AssertSame(PersistentDeck.Build(moved), taken);

        static string ElementRefOf(Slide slide)
        {
            return AgentInterface.ElementRef.Of(slide).ToString();
        }
    }

    [TestMethod]
    public void ASmallStore_ForgetsPages()
    {
        using Presentation presentation = PersistentDeck.Create(6);
        var measure = new MemoryRenderCacheStore();
        _ = PersistentDeck.Build(presentation, measure);
        var store = new MemoryRenderCacheStore(measure.SizeInBytes / 2);
        for (int round = 0; round < 2; round++)
        {
            PersistentDeck.AssertSame(PersistentDeck.Build(presentation), PersistentDeck.Build(presentation, store));
            Assert.IsLessThanOrEqualTo(store.MaxBytes, store.SizeInBytes);
        }
    }

    [TestMethod]
    public void SessionsOnManyThreads_ShareAStore()
    {
        using Presentation presentation = PersistentDeck.Create(8);
        List<ScenePage> expected = PersistentDeck.Build(presentation);
        var store = new MemoryRenderCacheStore();
        var results = new List<ScenePage>[6];
        _ = Parallel.For(0, results.Length, i => results[i] = PersistentDeck.Build(presentation, store));
        foreach (List<ScenePage> pages in results)
        {
            PersistentDeck.AssertSame(expected, pages);
        }
    }

    // Every entry is cut off at places all over it, and gets a wrong byte there.
    [TestMethod]
    public void DamagedEntries_AreMissesOrTheSamePage()
    {
        using Presentation presentation = PersistentDeck.Create(1);
        List<ScenePage> expected = PersistentDeck.Build(presentation);
        var kept = new DamagingStore(static value => value);
        _ = PersistentDeck.Build(presentation, kept);
        for (int step = 0; step < 60; step++)
        {
            int at = step;
            var cut = new DamagingStore(value => value[..(value.Length * at / 60)], kept);
            PersistentDeck.AssertSame(expected, PersistentDeck.Build(presentation, cut, out RenderCacheStage? stage));
            Assert.AreEqual(1, stage!.Builds);

            // A wrong number can be a valid page, so only that nothing fails can be asked for; the header is checked.
            _ = PersistentDeck.Build(presentation, new DamagingStore(
                value =>
                {
                    byte[] damaged = [.. value];
                    damaged[(value.Length - 1) * at / 60] ^= 0xFF;
                    return damaged;
                }, kept));
        }
    }

    [TestMethod]
    public void AStoreThatFails_FailsTheBuild()
    {
        using Presentation presentation = PersistentDeck.Create(1);
        IFontProvider fonts = TestFonts.Provider;
        _ = Assert.ThrowsExactly<IOException>(() => PersistentDeck.Build(presentation, new DamagingStore(static _ => throw new IOException("No connection.")), out _, fonts: fonts));
    }

    // Returns what was stored, damaged.
    private sealed class DamagingStore(Func<byte[], byte[]> damage, DamagingStore? source = null) : IRenderCacheStore
    {
        private readonly Dictionary<RenderCacheKey, byte[]> _values = source?._values ?? [];
        private readonly bool _isReadOnly = source is not null;

        public ValueTask<ReadOnlyMemory<byte>?> GetAsync(RenderCacheKey key, CancellationToken cancellationToken)
        {
            byte[] stored = _values.GetValueOrDefault(key) ?? [];
            byte[] value = damage(stored);
            return ValueTask.FromResult<ReadOnlyMemory<byte>?>(stored.Length == 0 ? null : value);
        }

        public ValueTask SetAsync(RenderCacheKey key, ReadOnlyMemory<byte> value, CancellationToken cancellationToken)
        {
            if (!_isReadOnly)
            {
                _values[key] = value.ToArray();
            }

            return ValueTask.CompletedTask;
        }
    }
}
