// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Reflection;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Images;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-051")]
public sealed class ImageEffectChainTests
{
    [TestMethod]
    public void Empty_HoldsNoEffects()
    {
        ImageEffectChain empty = ImageEffectChain.Empty;

        Assert.IsTrue(empty.IsEmpty);
        Assert.AreEqual(0, empty.Count);
        Assert.IsTrue(empty.AsSpan().IsEmpty);
        Assert.AreEqual("ImageEffectChain []", empty.ToString());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => empty[0]);
        Assert.AreSame(ImageEffectChain.Empty, ImageEffectChain.Create([]));
        Assert.AreSame(ImageEffectChain.Empty, ImageEffectChain.Create(Array.Empty<ImageEffect>().AsEnumerable()));
    }

    [TestMethod]
    public void Chains_CompareByValue()
    {
        Assert.AreEqual(ImageEffectChain.Empty, ImageEffectChain.Create([]));
        Assert.IsTrue(ImageEffectChain.Empty == ImageEffectChain.Empty);
        Assert.IsFalse(ImageEffectChain.Empty != ImageEffectChain.Empty);
        Assert.IsFalse(ImageEffectChain.Empty.Equals(null));
        Assert.IsFalse(ImageEffectChain.Empty == null);
        Assert.AreEqual(ImageEffectChain.Empty.GetHashCode(), ImageEffectChain.Create([]).GetHashCode());
    }

    [TestMethod]
    public void Create_RejectsNullSequenceAndNullElements()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ImageEffectChain.Create((System.Collections.Generic.IEnumerable<ImageEffect>)null!));
        Assert.ThrowsExactly<ArgumentException>(() => ImageEffectChain.Create(new ImageEffect?[] { null }.AsEnumerable()!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ImageEffectChain.Empty.Add(null!));
    }

    [TestMethod]
    public void ImageEffect_HierarchyIsClosed()
    {
        ConstructorInfo[] constructors = typeof(ImageEffect).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        Assert.IsTrue(typeof(ImageEffect).IsAbstract);
        Assert.IsTrue(constructors.Where(static c => !c.IsPrivate && !c.GetParameters().Any(static p => p.ParameterType == typeof(ImageEffect))).All(static c => c.IsFamilyAndAssembly),
            "The constructor is private protected, so no other assembly can derive from ImageEffect.");
    }
}
