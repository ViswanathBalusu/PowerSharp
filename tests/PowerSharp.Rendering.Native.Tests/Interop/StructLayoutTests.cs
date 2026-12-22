// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Interop;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StructLayoutTests
{
    [TestMethod]
    [Requirement("FR-NAT-090")]
    public void Layout_EveryStructAndField_MatchesTheAbiBaseline()
    {
        string file = Path.Combine(AppContext.BaseDirectory, "Baseline", IntPtr.Size == 8 ? "layout-ptr64.txt" : "layout-ptr32.txt");
        var expected = new List<PsLayoutEntry>();
        foreach (string line in File.ReadAllLines(file).Where(static line => line.Length > 0 && line[0] != '#'))
        {
            string[] parts = line.Split(' ');
            expected.Add(new PsLayoutEntry(parts[0], int.Parse(parts[1], CultureInfo.InvariantCulture), int.Parse(parts[2], CultureInfo.InvariantCulture)));
        }

        List<PsLayoutEntry> actual = PsLayout.Describe();

        CollectionAssert.AreEquivalent(expected, actual, string.Join("; ", actual.Except(expected)));
    }

    [TestMethod]
    [Requirement("FR-NAT-021")]
    public void IsCompatible_ShortTableOrOtherMajor_IsRefused()
    {
        int size = PsLayout.Describe().Single(static entry => entry.Name == "PsApi").Size;

        Assert.IsTrue(NativeApi.IsCompatible((uint)size, 1));
        Assert.IsTrue(NativeApi.IsCompatible((uint)size + 8, 1));
        Assert.IsFalse(NativeApi.IsCompatible((uint)size - 1, 1));
        Assert.IsFalse(NativeApi.IsCompatible((uint)size, 2));
    }
}
