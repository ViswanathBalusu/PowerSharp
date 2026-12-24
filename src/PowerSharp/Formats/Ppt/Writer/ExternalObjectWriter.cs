// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Collects what the shapes and texts of a save refer to by number: the external objects (hyperlinks, media, OLE objects and controls share one row of
/// identifiers) and the sounds. It writes the <c>ExObjListContainer</c> and the <c>SoundCollectionContainer</c> ([MS-PPT] 2.10.1, 2.4.16.1).
/// </summary>
internal sealed class ExternalObjectWriter
{
    private const ushort CollectionInstance = 5;
    private const string SoundExtension = ".WAV";

    private readonly List<Action<RecordWriter, uint>> _objects = [];
    private readonly List<(string Name, ReadOnlyMemory<byte> Data)> _sounds = [];
    private readonly Dictionary<(string Name, int Length, int Hash), List<int>> _places = [];

    /// <summary>Adds an object.</summary>
    /// <param name="write">Writes its container; it gets the identifier, and is called when the document is written.</param>
    /// <returns>The identifier, from 1.</returns>
    internal uint Add(Action<RecordWriter, uint> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        _objects.Add(write);
        return (uint)_objects.Count;
    }

    /// <summary>Adds a sound. A sound with the same name and bytes is one sound.</summary>
    /// <param name="name">The name.</param>
    /// <param name="data">The bytes of a WAV file; none for a sound that the file only names.</param>
    /// <returns>The identifier, from 1.</returns>
    internal uint AddSound(string name, ReadOnlyMemory<byte> data)
    {
        ArgumentNullException.ThrowIfNull(name);
        var hash = default(HashCode);
        hash.AddBytes(data.Span);
        (string, int, int) key = (name, data.Length, hash.ToHashCode());
        if (!_places.TryGetValue(key, out List<int>? places))
        {
            places = [];
            _places.Add(key, places);
        }

        foreach (int place in places)
        {
            if (_sounds[place].Data.Span.SequenceEqual(data.Span))
            {
                return (uint)place + 1;
            }
        }

        places.Add(_sounds.Count);
        _sounds.Add((name, data));
        return (uint)_sounds.Count;
    }

    /// <summary>Writes the <c>ExObjListContainer</c> when there are objects.</summary>
    /// <param name="writer">The writer, in the document container.</param>
    internal void WriteList(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (_objects.Count == 0)
        {
            return;
        }

        writer.BeginContainer((ushort)RecordType.ExternalObjectList);
        writer.BeginAtom((ushort)RecordType.ExternalObjectListAtom);
        writer.WriteUInt32((uint)_objects.Count);
        writer.EndAtom();
        for (int i = 0; i < _objects.Count; i++)
        {
            _objects[i](writer, (uint)i + 1);
        }

        writer.EndContainer();
    }

    /// <summary>Writes the <c>SoundCollectionContainer</c> when there are sounds.</summary>
    /// <param name="writer">The writer, in the document container.</param>
    internal void WriteSounds(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (_sounds.Count == 0)
        {
            return;
        }

        writer.BeginContainer((ushort)RecordType.SoundCollection, CollectionInstance);
        writer.BeginAtom((ushort)RecordType.SoundCollectionAtom);
        writer.WriteUInt32((uint)_sounds.Count);
        writer.EndAtom();
        for (int i = 0; i < _sounds.Count; i++)
        {
            writer.BeginContainer((ushort)RecordType.Sound);
            ProgTagWriter.WriteString(writer, SoundCollectionReader.NameInstance, _sounds[i].Name);
            ProgTagWriter.WriteString(writer, SoundCollectionReader.ExtensionInstance, SoundExtension);
            ProgTagWriter.WriteString(writer, SoundCollectionReader.IdInstance, (i + 1).ToString(CultureInfo.InvariantCulture));
            if (!_sounds[i].Data.IsEmpty)
            {
                writer.WriteAtom((ushort)RecordType.SoundDataBlob, _sounds[i].Data.Span);
            }

            writer.EndContainer();
        }

        writer.EndContainer();
    }
}
