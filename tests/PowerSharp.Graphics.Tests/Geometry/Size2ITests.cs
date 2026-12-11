// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Geometry;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-DLS-008")]
public sealed class Size2ITests
{
    [TestMethod]
    public void Default_IsTheEmptyZeroSize()
    {
        Size2I size = default;

        Assert.AreEqual(0, size.Width);
        Assert.AreEqual(0, size.Height);
        Assert.IsTrue(size.IsEmpty);
        Assert.AreEqual(0L, size.PixelCount);
    }

    [TestMethod]
    public void IsEmpty_ZeroOrNegativeExtent_IsTrue()
    {
        Assert.IsTrue(new Size2I(0, 10).IsEmpty);
        Assert.IsTrue(new Size2I(10, 0).IsEmpty);
        Assert.IsTrue(new Size2I(-1, 10).IsEmpty);
        Assert.IsTrue(new Size2I(10, -1).IsEmpty);
        Assert.IsFalse(new Size2I(1, 1).IsEmpty);
    }

    [TestMethod]
    public void PixelCount_LargeSize_DoesNotOverflow()
    {
        var size = new Size2I(65536, 65536);

        Assert.AreEqual(4_294_967_296L, size.PixelCount);
        Assert.AreEqual((long)int.MaxValue * int.MaxValue, new Size2I(int.MaxValue, int.MaxValue).PixelCount);
    }

    [TestMethod]
    public void PixelCount_NegativeExtent_IsZero()
    {
        Assert.AreEqual(0L, new Size2I(-3, -4).PixelCount);
    }

    [TestMethod]
    public void Equality_IsStructural()
    {
        Assert.AreEqual(new Size2I(1920, 1080), new Size2I(1920, 1080));
        Assert.AreNotEqual(new Size2I(1920, 1080), new Size2I(1080, 1920));
        Assert.AreEqual(new Size2I(4, 5).GetHashCode(), new Size2I(4, 5).GetHashCode());
    }

    [TestMethod]
    public void ToSizeF_ConvertsBothExtents()
    {
        Assert.AreEqual(new SizeF(1920f, 1080f), new Size2I(1920, 1080).ToSizeF());
    }

    [TestMethod]
    public void ToString_UsesInvariantCulture()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            odd.NumberFormat.NegativeSign = "~";
            CultureInfo.CurrentCulture = odd;

            Assert.AreEqual("1920 x 1080", new Size2I(1920, 1080).ToString());
            Assert.AreEqual("-1 x 2", new Size2I(-1, 2).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [TestMethod]
    public void PublicSurface_DoesNotExposeSystemDrawing()
    {
        foreach (PropertyInfo property in typeof(Size2I).GetProperties())
        {
            Assert.AreNotEqual("System.Drawing", property.PropertyType.Namespace);
        }
    }
}
