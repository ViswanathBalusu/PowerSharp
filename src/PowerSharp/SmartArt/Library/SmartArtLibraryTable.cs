// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Threading;

namespace PowerSharp.SmartArt;

/// <summary>The rows of <c>layouts.json</c> and <c>styles.json</c>, and the definitions that they name, each read when it is first asked for.</summary>
/// <typeparam name="TMember">The enumeration of the entries.</typeparam>
/// <typeparam name="TInfo">What the library tells about an entry.</typeparam>
/// <typeparam name="TDefinition">The definition of an entry. The annotation is what <see cref="Lazy{T}"/> asks for; the constructor is not used.</typeparam>
internal sealed class SmartArtLibraryTable<TMember, TInfo, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TDefinition>
    where TMember : struct, Enum
    where TDefinition : class
{
    private readonly FrozenDictionary<TMember, Lazy<TDefinition>> _definitions;
    private readonly FrozenDictionary<string, TMember> _members;
    private int _readCount;

    /// <summary>Creates the table.</summary>
    /// <param name="rows">The rows of the file.</param>
    /// <param name="createInfo">Creates the public description of a row.</param>
    /// <param name="read">Reads the definition at a resource path.</param>
    public SmartArtLibraryTable(JsonElement rows, Func<TMember, JsonElement, TInfo> createInfo, Func<string, TDefinition> read)
    {
        var infos = new List<TInfo>();
        var members = new Dictionary<string, TMember>(StringComparer.Ordinal);
        var definitions = new Dictionary<TMember, Lazy<TDefinition>>();
        foreach (JsonElement row in rows.EnumerateArray())
        {
            TMember member = Enum.Parse<TMember>(row.GetProperty("member").GetString()!);
            infos.Add(createInfo(member, row));
            members.Add(row.GetProperty("uniqueId").GetString()!, member);
            if (row.GetProperty("definition").GetString() is { } path)
            {
                definitions.Add(member, new Lazy<TDefinition>(() => ReadCounted(path), LazyThreadSafetyMode.ExecutionAndPublication));
            }
        }

        Infos = infos.AsReadOnly();
        _members = members.ToFrozenDictionary(StringComparer.Ordinal);
        _definitions = definitions.ToFrozenDictionary();

        TDefinition ReadCounted(string path)
        {
            _ = Interlocked.Increment(ref _readCount);
            return read(path);
        }
    }

    /// <summary>Gets the descriptions in the order of the file.</summary>
    public IReadOnlyList<TInfo> Infos { get; }

    /// <summary>Gets how many definitions were read.</summary>
    public int ReadCount => Volatile.Read(ref _readCount);

    /// <summary>Finds the member with an identifier.</summary>
    /// <param name="uniqueId">The identifier, compared ordinally. The suffix <c>#</c> and a number is left out: PowerPoint adds it when it saves a definition that has a built-in identifier but is not its own text.</param>
    /// <returns>The member, or <see langword="null"/> when no entry has the identifier.</returns>
    public TMember? Find(string uniqueId)
    {
        ReadOnlySpan<char> id = uniqueId;
        int suffix = id.LastIndexOf('#');
        if (suffix >= 0 && suffix < id.Length - 1 && !id[(suffix + 1)..].ContainsAnyExceptInRange('0', '9'))
        {
            id = id[..suffix];
        }

        return _members.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(id, out TMember member) ? member : null;
    }

    /// <summary>Gets the definition of an entry.</summary>
    /// <param name="member">The entry.</param>
    /// <returns>The definition, or <see langword="null"/> when the library has none.</returns>
    public TDefinition? Get(TMember member)
    {
        return _definitions.TryGetValue(member, out Lazy<TDefinition>? definition) ? definition.Value : null;
    }
}
