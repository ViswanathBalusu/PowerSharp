// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>Writes a package with one main part, the pictures and sounds that it uses and what else its writer adds, for a round-trip record or property.</summary>
/// <remarks>
/// A file has one package for each shape that needs one, so a package holds only the pictures that its main part asks for, and making one does not look at the rest of the
/// presentation.
/// </remarks>
internal sealed class RoundTripPackageWriter : IDisposable
{
    private readonly OperationScope _scope;
    private readonly string _relationship;
    private readonly ImagePartWriter _pictures;
    private readonly Dictionary<HyperlinkSound, PartName> _sounds = [];

    /// <summary>Initializes the package with an empty main part.</summary>
    /// <param name="name">The name of the main part.</param>
    /// <param name="contentType">The content type of the main part.</param>
    /// <param name="relationship">The type of the relationship that leads to the main part.</param>
    /// <param name="presentation">Has the pictures.</param>
    /// <param name="scope">The save.</param>
    internal RoundTripPackageWriter(PartName name, string contentType, string relationship, Presentation presentation, OperationScope scope)
    {
        _scope = scope;
        _relationship = relationship;
        Package = OpcPackage.Create();
        Part = Package.AddPart(name, contentType);
        _pictures = new ImagePartWriter(presentation, new PartNameAllocator(), ImageDeduplication.Full, scope.Diagnostics, plansUsedImages: false);
        Images = _pictures.CreateHost(Part.Relationships);
        Hyperlinks = new RelationshipHyperlinkHost(Part.Relationships, new HyperlinkPartBindings { AddAudio = AddSound });
    }

    /// <summary>Gets the package.</summary>
    internal OpcPackage Package { get; }

    /// <summary>Gets the main part.</summary>
    internal OpcPart Part { get; }

    /// <summary>Gets what makes the relationships to hyperlinks.</summary>
    internal RelationshipHyperlinkHost Hyperlinks { get; }

    /// <summary>Gets what makes the relationships to pictures.</summary>
    internal RelationshipBlipWriteHost Images { get; }

    /// <inheritdoc/>
    public void Dispose()
    {
        ((IDisposable)Package).Dispose();
    }

    /// <summary>Names the contents of the pictures that the main part has asked for, in that order, so that two packages can be compared.</summary>
    /// <returns>The hashes of the pictures.</returns>
    internal string DescribePictures()
    {
        var text = new StringBuilder();
        foreach (PartName name in _pictures.Entries.Select(static entry => entry.Part.Name))
        {
            if (_pictures.TryGetContent(name, out IBlobSource? source))
            {
                using Stream input = source.OpenRead();
                _ = text.Append(' ').Append(Convert.ToHexString(SHA256.HashData(input)));
            }
        }

        return text.ToString();
    }

    /// <summary>Adds the pictures and writes the package.</summary>
    /// <returns>The bytes of the package, which are the same for the same content.</returns>
    internal ReadOnlyMemory<byte> Finish()
    {
        foreach (PartPlanEntry entry in _pictures.Entries)
        {
            if (_pictures.TryGetContent(entry.Part.Name, out IBlobSource? source))
            {
                using Stream output = Package.AddPart(entry.Part.Name, entry.Part.ContentType).OpenWrite();
                using Stream input = source.OpenRead();
                input.CopyTo(output);
            }
        }

        _ = Package.Relationships.AddInternal(_relationship, Part.Name, "rId1");
        using var content = new MemoryStream();

        // The package reports progress of its own, which must not count as progress of the save.
        using (OperationScope nested = _scope.BeginNested())
        {
            Package.Save(content, new PackageWriteOptions(), null, nested);
        }

        return content.ToArray();
    }

    private PartName AddSound(HyperlinkSound sound)
    {
        if (!_sounds.TryGetValue(sound, out PartName name))
        {
            name = PartName.Parse(string.Create(CultureInfo.InvariantCulture, $"/drs/media/audio{_sounds.Count + 1}.wav"));
            using Stream output = Package.AddPart(name, "audio/wav").OpenWrite();
            output.Write(sound.Data.Span);
            _sounds.Add(sound, name);
        }

        return name;
    }
}
