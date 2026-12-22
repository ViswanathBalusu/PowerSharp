// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Transitions;
using static PowerSharp.Tests.Import.ImportDecks;

namespace PowerSharp.Tests.Import;

/// <summary>Tests of the clone hooks and of the copied blobs (T07.14.04, FR-DOM-283).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-283")]
public sealed class CloneHooksTests
{
    [TestMethod]
    public void TheTable_HasTheChaptersInOrder()
    {
        Assert.AreEqual("pictures media ole model3D charts smartArt fonts", string.Join(' ', CloneHooks.All.Select(static hook => hook.Name)));
    }

    [TestMethod]
    public void TheHooks_RunInOrder_ForEachShape_AndOnceAtTheEnd()
    {
        using Presentation source = Create();
        using var target = Presentation.Create();
        var calls = new List<string>();
        target.Importer.Hooks = [Fake("a"), Fake("b")];

        _ = target.Importer.ImportSlides(source, [source.Slides[1]], 0);

        string[] shapes = [.. source.Slides[1].Shapes.Shapes.Select(static shape => shape.Name)];
        CollectionAssert.AreEqual(shapes.SelectMany(static name => new[] { "a:" + name, "b:" + name }).Concat(["a.", "b."]).ToArray(), calls);

        CloneHook Fake(string name)
        {
            return new CloneHook(name)
            {
                OnShape = (importer, clone) =>
                {
                    Assert.AreSame(target, importer.Target);
                    Assert.IsNull(clone.Tree, "The copy is still detached.");
                    calls.Add(name + ":" + clone.Name);
                },
                OnCompleted = _ => calls.Add(name + "."),
            };
        }
    }

    [TestMethod]
    public void Blobs_AreCopiedOnce()
    {
        using var source = new BlobStore();
        using var target = new BlobStore();
        BlobId first = source.Add("one"u8);
        BlobId second = source.Add("two"u8);
        _ = target.Add("two"u8);
        var importer = new BlobTransfer(source, target);

        foreach (BlobId id in new[] { first, second, first, second })
        {
            Assert.AreEqual(id, importer.Import(id));
        }

        Assert.AreEqual(1, importer.CopiedCount);
        Assert.AreEqual(1, importer.SharedCount);
        Assert.AreEqual(2, target.Count);
        Assert.AreEqual(3L, target.Get(first).Length);
    }

    [TestMethod]
    public void PicturesAndSounds_OfRepeatedImports_AreStoredOnce()
    {
        using Presentation source = Create();
        using var target = Presentation.Create();

        ImportResult result = target.Importer.ImportSlides(source, [.. source.Slides], 0);
        _ = target.Importer.ImportSlides(source, [source.Slides[0]], 0);

        Assert.HasCount(1, target.Images);
        BlobId sound = ((StartTransitionSound)result.Slides[0].Transition!.Sound!).Audio;
        source.Dispose();
        Assert.IsTrue(target.Blobs.Contains(sound));
        using Presentation again = Reload(target);
        Assert.HasCount(1, again.Images);
        Assert.AreEqual(sound, ((StartTransitionSound)again.Slides[0].Transition!.Sound!).Audio);
        Assert.AreEqual(sound, ((StartTransitionSound)again.Slides[1].Transition!.Sound!).Audio);
    }
}
