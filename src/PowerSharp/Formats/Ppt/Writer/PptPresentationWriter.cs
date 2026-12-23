// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Turns a presentation into the streams of a .ppt file: the document, the masters, the slides and notes with their text, the persist directory and the current user (S22.19).
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The pages are written first, each into a buffer, because the document container in front of them names their fonts and shapes. Then the persist objects go to the stream in the
/// order of their identifiers.
/// </para>
/// <para>
/// <b>Not connected.</b> <see cref="PptFormat"/> does not call it: with <see cref="PptContentStage"/> alone every shape without text is missing in the file. It is connected when the
/// drawings, pictures and objects are written.
/// </para>
/// </remarks>
internal static class PptPresentationWriter
{
    /// <summary>Writes the streams.</summary>
    /// <param name="presentation">The presentation; it is not changed.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="stage">Writes the content that is not document, page or text, or <see langword="null"/> for the least that the format needs.</param>
    /// <returns>The streams, for <see cref="PptPackageWriter"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static PptPackageParts Write(Presentation presentation, PptSaveOptions options, OperationScope scope, PptContentStage? stage = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        var content = new MemoryStream();
        var writer = new RecordWriter(content, scope.Diagnostics, PptStreamSet.PowerPointDocumentName);
        var persist = new PersistWriter(writer, scope.Diagnostics);
        var plan = PptWritePlan.Create(presentation, options.WriteRoundTripRecords, persist.Allocate);
        var context = new PptWriteContext(presentation, options, scope, plan, stage ?? new PptContentStage());
        var pages = new List<byte[]>(plan.Pages.Length);
        foreach (PptPageEntry page in plan.Pages)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            pages.Add(WritePage(page, context));
        }

        _ = persist.BeginObject(PersistWriter.DocumentPersistId);
        DocumentWriter.Write(writer, context);
        uint lastSlide = 0;
        for (int i = 0; i < pages.Count; i++)
        {
            _ = persist.BeginObject(plan.Pages[i].PersistId);
            writer.WriteRecord(pages[i]);
            lastSlide = lastSlide == 0 && plan.Pages[i].Role == PptPageRole.Slide ? plan.Pages[i].RecordId : lastSlide;
        }

        PersistWriteResult result = persist.Complete(lastSlide, LastViewTable.FromViewType(presentation.ViewPropertiesForReading.EffectiveLastView));
        PropertySetStreams properties = PropertySetBuilder.Build(
            presentation.Properties, PropertySetBuilder.DefaultSourceCodePage, options.WriteThumbnail, null, scope.Diagnostics);
        return new PptPackageParts(
            new StreamContent(content.ToArray()),
            PersistWriter.BuildCurrentUser(presentation.Properties.Core.LastModifiedBy, result.UserEditOffset),
            null,
            properties.SummaryInformation,
            properties.DocumentSummaryInformation);
    }

    private static byte[] WritePage(PptPageEntry page, PptWriteContext context)
    {
        using var content = new MemoryStream();
        var writer = new RecordWriter(content, context.Scope.Diagnostics, PptStreamSet.PowerPointDocumentName);
        switch (page.Role)
        {
            case PptPageRole.MainMaster or PptPageRole.ContentMaster or PptPageRole.TitleMaster:
                MasterWriter.Write(writer, page, context);
                break;
            case PptPageRole.Slide:
                SlideWriter.WriteSlide(writer, page, context);
                break;
            default:
                SlideWriter.WriteNotes(writer, page, context);
                break;
        }

        return content.ToArray();
    }

    private sealed class StreamContent(byte[] content) : IBlobSource
    {
        public long Length => content.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(content, writable: false);
        }
    }
}
