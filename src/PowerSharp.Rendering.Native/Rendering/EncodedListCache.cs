// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Binary;
using PowerSharp.Rendering.Native.Interop;

namespace PowerSharp.Rendering.Native.Rendering;

/// <summary>Loads and releases native display lists. <see cref="NativeApi"/> is the implementation.</summary>
internal interface INativeListStore
{
    /// <summary>Calls <c>display_list_load</c>; <paramref name="list"/> is 0 unless the status is <see cref="PsStatus.Ok"/>.</summary>
    PsStatus LoadList(nint context, ReadOnlySpan<byte> data, out nint list);

    /// <summary>Calls <c>display_list_release</c>.</summary>
    void ReleaseList(nint list);
}

/// <summary>A native display list; released once, at the latest by its finalizer.</summary>
internal sealed class NativeListHandle : SafeHandle
{
    private readonly INativeListStore _store;

    internal NativeListHandle(nint list, INativeListStore store)
        : base(0, ownsHandle: true)
    {
        _store = store;
        SetHandle(list);
    }

    public override bool IsInvalid => handle == 0;

    protected override bool ReleaseHandle()
    {
        _store.ReleaseList(handle);
        return true;
    }
}

/// <summary>The bytes and the native handle of one display list.</summary>
internal readonly record struct EncodedList(byte[] Bytes, NativeListHandle Handle)
{
    private const int MinorVersionOffset = 6;

    /// <summary>The minor version of the format that the bytes need (docs/formats/psdl.md section 3).</summary>
    internal int MinorVersion => BinaryPrimitives.ReadUInt16LittleEndian(Bytes.AsSpan(MinorVersionOffset));
}

/// <summary>
/// Encodes each <see cref="DisplayList"/> once and loads it once (FR-NAT-095). The entry lives as long as the list: when the
/// list is collected the entry becomes unreachable and the handle's finalizer releases the native list; <see cref="Dispose"/>
/// releases the rest.
/// </summary>
internal sealed class EncodedListCache(INativeListStore store) : IDisposable
{
    private readonly ConditionalWeakTable<DisplayList, Entry> _entries = [];
    private readonly Lock _gate = new();
    private bool _disposed;

    /// <summary>The encoded form of the list. A failed load keeps the bytes and returns the status.</summary>
    internal PsStatus Get(DisplayList list, nint context, out EncodedList encoded)
    {
        ArgumentNullException.ThrowIfNull(list);
        encoded = default;
        Entry entry;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            entry = _entries.GetValue(list, static _ => new Entry());
        }

        lock (entry.Gate)
        {
            entry.Bytes ??= Encode(list);
            if (entry.Handle is null || entry.Handle.IsClosed)
            {
                PsStatus status = store.LoadList(context, entry.Bytes, out nint loaded);
                if (status != PsStatus.Ok)
                {
                    return status;
                }

                entry.Handle = new NativeListHandle(loaded, store);
            }

            encoded = new EncodedList(entry.Bytes, entry.Handle);
            return PsStatus.Ok;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (KeyValuePair<DisplayList, Entry> pair in _entries)
            {
                lock (pair.Value.Gate)
                {
                    pair.Value.Handle?.Dispose();
                }
            }

            _entries.Clear();
        }
    }

    private static byte[] Encode(DisplayList list)
    {
        var buffer = new ArrayBufferWriter<byte>();
        PsdlWriter.Write(list, buffer);
        return buffer.WrittenSpan.ToArray();
    }

    private sealed class Entry
    {
        public Lock Gate { get; } = new();

        public byte[]? Bytes { get; set; }

        public NativeListHandle? Handle { get; set; }
    }
}
