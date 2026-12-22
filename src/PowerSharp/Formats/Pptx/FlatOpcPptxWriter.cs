// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using PowerSharp.Packaging.FlatOpc;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Writes a planned PPTX package as flat OPC XML (spec 21 section 4; FR-PPTX-201, SR-PPTX-050): the <c>mso-application</c> processing instruction and
/// the parts in the order of section 6.7, XML parts inline and binary parts as base64 lines of 76 characters.
/// </summary>
/// <remarks>
/// The parts are first written by <see cref="PptxWriter"/> into an uncompressed package in a temporary file, so that the flat document holds exactly what
/// the ZIP form of the same save holds, in the same order. Binary parts are copied from the blob store into that file and from there into the document in
/// chunks; no part is held in memory as a whole.
/// </remarks>
internal static class FlatOpcPptxWriter
{
    /// <summary>Writes the document.</summary>
    /// <param name="output">The writable stream; it is neither sought nor closed.</param>
    /// <param name="plan">The planned parts and their order.</param>
    /// <param name="content">The content of the parts that are written from the model.</param>
    /// <param name="source">The entries of the source package that the plan copies, if it copies any.</param>
    /// <param name="settings">The settings of the save.</param>
    /// <param name="scope">The operation of the save.</param>
    public static void Write(Stream output, PartPlan plan, IPptxPartContent? content, IRawEntrySource? source, PptxSaveSettings settings, OperationScope scope)
    {
        using FileStream archive = scope.TemporaryFiles.Create();

        // Nothing is kept of the temporary package, so compressing it would only cost time.
        ZipWriteOptions stored = settings.Zip with { CompressionLevel = ZipWriteOptions.MinCompressionLevel };
        _ = PptxWriter.Write(archive, plan, content, source, stored, scope);
        archive.Position = 0;

        // The archive has used up the progress of the save, so the copy into the flat document runs in a scope of its own, which reports none.
        using OperationScope copy = scope.BeginNested();
        using var package = OpcPackage.Open(archive, new PackageReadOptions(), copy);
        PartName[] order = [.. plan.Order.Where(static entry => entry.Kind == ZipEntryKind.Part).Select(static entry => entry.Part)];
        FlatOpcWriter.Write(package, output, new PackageWriteOptions { RelationshipsBeforeSourcePart = true }, order, copy);
        copy.Complete();
    }
}
