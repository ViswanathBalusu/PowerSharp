// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Xml;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Packaging.Xml;

/// <summary>
/// What the safe readers of one load can share instead of allocating it again for every part (spec 06 section 6.15, NFR-PPTX-005): the
/// <see cref="XmlNameTable"/> that every reader atomizes its names in, the settings of the framework reader, and the buffer in which the
/// encoding policy looks at the first bytes of a part.
/// </summary>
/// <remarks>
/// <para>
/// A reader of the framework cannot be used for a second document, but its name table can be, and a load that reads a thousand parts of the
/// same vocabulary then holds each name once instead of once for every part. The settings that
/// <see cref="SafeXml.CreateReader(System.IO.Stream, SafeXmlReaderOptions, PowerSharp.Primitives.Operations.OperationScope, string?, SafeXmlReaderResources?, long?)"/>
/// builds from the options and the limits are kept as long as the options and the limits stay the same.
/// </para>
/// <para>
/// What a reader shares changes nothing it reads: names, values, positions, limits and diagnostics are those of a reader without resources.
/// <b>Threads.</b> <see cref="XmlNameTable"/> is not thread-safe, so an instance is for one thread at a time, and every reader created from it
/// must be used on that thread. A load that reads parts in parallel gives each worker an instance.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class SafeXmlReaderResources
{
    private XmlReaderSettings? _settings;
    private XmlDtdPolicy _settingsDtd;
    private long _settingsMaxBytes;
    private PlainXmlNames? _names;
    private object? _keptFor;
    private PlainXmlDocument? _kept;

    /// <summary>Initializes the resources.</summary>
    /// <param name="nameTable">The name table that every reader created from the resources atomizes its names in, or <see langword="null"/> for a new one.</param>
    public SafeXmlReaderResources(XmlNameTable? nameTable = null)
    {
        NameTable = nameTable ?? new NameTable();
    }

    /// <summary>Gets the name table that the readers created from the resources atomize their names in.</summary>
    public XmlNameTable NameTable { get; }

    /// <summary>Gets or sets what reads parts on other threads before the load comes to them, or <see langword="null"/>.</summary>
    internal XmlPartReadAhead? ReadAhead { get; set; }

    /// <summary>Gets the names of the scanned parts. A document keeps the instance it was scanned with.</summary>
    internal PlainXmlNames Names => _names = _names is { IsCrowded: false } names ? names : new PlainXmlNames(NameTable);

    /// <summary>Keeps a scanned part for the next reader of the same part, in place of the one kept before.</summary>
    /// <param name="part">What stands for the part, or <see langword="null"/> to keep nothing new.</param>
    /// <param name="document">The part.</param>
    internal void Keep(object? part, PlainXmlDocument document)
    {
        if (part is not null)
        {
            _kept?.Dispose();
            (_keptFor, _kept) = (part, document);
        }
    }

    /// <summary>Gives the scanned part that was kept, once.</summary>
    /// <param name="part">What stands for the part.</param>
    /// <returns>The part, which belongs to the caller now, or <see langword="null"/> when another one or none is there.</returns>
    internal PlainXmlDocument? TakeKept(object part)
    {
        if (!ReferenceEquals(part, _keptFor))
        {
            return null;
        }

        PlainXmlDocument? document = _kept;
        (_keptFor, _kept) = (null, null);
        return document;
    }

    /// <summary>Returns the settings of the framework reader for the options and the limits; the same instance while they do not change.</summary>
    internal XmlReaderSettings GetSettings(SafeXmlReaderOptions options, ResourceLimits limits)
    {
        if (_settings is null || _settingsDtd != options.Dtd || _settingsMaxBytes != limits.MaxXmlPartBytes)
        {
            XmlReaderSettings settings = SafeXml.CreateReaderSettings(options, limits);
            settings.NameTable = NameTable;
            _settings = settings;
            _settingsDtd = options.Dtd;
            _settingsMaxBytes = limits.MaxXmlPartBytes;
        }

        return _settings;
    }
}
