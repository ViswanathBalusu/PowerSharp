// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Testing;

/// <summary>Reads how many bytes the objects that are still in use take, for tests and benchmarks of memory budgets.</summary>
/// <remarks>
/// <para>
/// <see cref="GC.GetTotalMemory(bool)"/> is not used, also not after a full collection: .NET 10.0.16 on macOS (Arm64) counts the objects of the
/// small object heap that survived a collection twice there, with the server and with the workstation collector, so that a 64-byte object reads as
/// 128 bytes. .NET 11.0.1 on the same computer does not. The report of the collection itself is right on both: the size of the heap after it
/// without the free space between the objects.
/// </para>
/// <para>The figure is that of the whole process, so a test that uses it must not run beside others (<c>[DoNotParallelize]</c>).</para>
/// </remarks>
public static class RetainedMemory
{
    private const int MaxRounds = 10;
    private const long Settled = 1024;

    /// <summary>Collects until a further collection frees less than 1 KB, and reads the size of what is left.</summary>
    /// <remarks>
    /// One collection is not enough: pools and finalizers let go of objects only after it, which would be freed between two readings and make the
    /// objects that a test keeps look smaller than they are.
    /// </remarks>
    /// <returns>The bytes of all objects in use, in every generation and in the large and pinned object heaps.</returns>
    public static long Read()
    {
        long bytes = ReadOnce();
        for (int round = 1; round < MaxRounds; round++)
        {
            long before = bytes;
            bytes = ReadOnce();
            if (before - bytes < Settled)
            {
                break;
            }
        }

        return bytes;
    }

    private static long ReadOnce()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GCMemoryInfo info = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        return info.HeapSizeBytes - info.FragmentedBytes;
    }
}
