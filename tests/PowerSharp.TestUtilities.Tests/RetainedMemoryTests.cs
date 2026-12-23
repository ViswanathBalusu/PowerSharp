// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PowerSharp.Testing.Tests;

/// <summary>Tests <see cref="RetainedMemory"/> with objects whose size is known. The figure is that of the process, so they run alone.</summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
public sealed class RetainedMemoryTests
{
    private const int Count = 10_000;

    [TestMethod]
    [DataRow(40)]
    [DataRow(3 * 1024)]
    public void Read_ObjectsInUse_CountsEachOnce(int length)
    {
        object[] keep = new object[Count];
        long before = RetainedMemory.Read();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < keep.Length; i++)
        {
            keep[i] = new byte[length];
        }

        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        long kept = RetainedMemory.Read() - before;
        GC.KeepAlive(keep);

        // What the test host itself allocates or frees meanwhile is far below 4 bytes per object.
        Assert.AreEqual(allocated / (double)Count, kept / (double)Count, 4);
    }

    [TestMethod]
    public void Read_ObjectsNoLongerInUse_AreNotCounted()
    {
        long before = RetainedMemory.Read();
        for (int i = 0; i < Count; i++)
        {
            GC.KeepAlive(new byte[1024]);
        }

        Assert.AreEqual(0, (RetainedMemory.Read() - before) / (double)Count, 4);
    }
}
