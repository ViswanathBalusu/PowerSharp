// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Rc4;
using PowerSharp.Vba;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Turns a presentation into the streams of a .ppt file: the document, the masters, the slides and notes with their text, the persist directory and the current user (S22.19).
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The pages are written first, each into a buffer, because the document container in front of them names their fonts and shapes. Then the persist objects go to the stream in the
/// order of their identifiers. With a password, <see cref="PptEncryptionStage"/> encrypts them at the end.
/// </para>
/// <para>
/// <b>Losses.</b> <see cref="PptConversionPlanner"/> calls it for a save and for a preview, with a <see cref="PptWriteRequest"/> that puts what only the writers find into the report of the plan.
/// </para>
/// </remarks>
internal static class PptPresentationWriter
{
    /// <summary>Writes the streams.</summary>
    /// <param name="presentation">The presentation; it is not changed.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="stage">Writes the content that is not document, page or text, or <see langword="null"/> for the stage of a save.</param>
    /// <param name="services">Renders and converts what the core cannot, or <see langword="null"/> for none.</param>
    /// <param name="request">What a planned save adds, or <see langword="null"/> for the whole presentation with its password.</param>
    /// <returns>The streams, for <see cref="PptPackageWriter"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static PptPackageParts Write(Presentation presentation, PptSaveOptions options, OperationScope scope, PptContentStage? stage = null, LayoutServices? services = null, PptWriteRequest? request = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        PptWriteLosses? losses = request?.Losses;
        DocumentProperties source = request?.Properties ?? presentation.Properties;
        using PptEncryptionStage? encryption = request is { Encrypts: false } ? null : PptEncryptionStage.Create(presentation.ExistingSecurity, scope);
        var content = new MemoryStream();
        var writer = new RecordWriter(content, scope.Diagnostics, PptStreamSet.PowerPointDocumentName);
        var persist = new PersistWriter(writer, scope.Diagnostics);
        var plan = PptWritePlan.Create(presentation, options.WriteRoundTripRecords, persist.Allocate, request?.Slides);
        using var context = new PptWriteContext(presentation, options, scope, plan, stage ?? new PptDrawingStage(presentation, options, scope, services, losses, request?.VbaSignature), services, losses, request?.Forms);
        using DowngradedOoxmlTagWriter? copies = options.PreserveDowngradedOoxml && request is { Encrypts: true } ? new DowngradedOoxmlTagWriter(context) : null;
        var pages = new List<byte[]>(plan.Pages.Length);
        foreach (PptPageEntry page in plan.Pages)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            byte[] records = WritePage(page, context);
            pages.Add(copies?.AddTag(page, records) ?? records);
        }

        context.Stage.AllocateStorages(persist.Allocate);
        encryption?.Allocate(persist);
        _ = persist.BeginObject(PersistWriter.DocumentPersistId);
        DocumentWriter.Write(writer, context);
        uint lastSlide = 0;
        for (int i = 0; i < pages.Count; i++)
        {
            _ = persist.BeginObject(plan.Pages[i].PersistId);
            writer.WriteRecord(pages[i]);
            lastSlide = lastSlide == 0 && plan.Pages[i].Role == PptPageRole.Slide ? plan.Pages[i].RecordId : lastSlide;
        }

        context.Stage.WriteStorages(persist, writer);
        encryption?.WriteSession(persist, writer);
        PersistWriteResult result = persist.Complete(lastSlide, LastViewTable.FromViewType(presentation.ViewPropertiesForReading.EffectiveLastView));
        PropertySetStreams properties = PropertySetBuilder.Build(
            source, PropertySetBuilder.DefaultSourceCodePage, options.WriteThumbnail, null, scope.Diagnostics, losses: losses);
        string? lastModifiedBy = source.Core.LastModifiedBy;
        IBlobSource? pictures = context.Stage.GetPictureStream();
        if (encryption is null)
        {
            return new PptPackageParts(
                new StreamContent(content.ToArray()),
                PersistWriter.BuildCurrentUser(lastModifiedBy, result.UserEditOffset),
                pictures,
                properties.SummaryInformation,
                properties.DocumentSummaryInformation,
                presentation.PptSource?.Parts);
        }

        encryption.EncryptDocument(content, result);
        PptSummaryOutput summary = encryption.PrepareProperties(properties);
        return new PptPackageParts(
            new StreamContent(content.ToArray()),
            PptPersistEncryptor.BuildCurrentUser(lastModifiedBy, result.UserEditOffset),
            encryption.EncryptPictures(pictures) is { } encrypted ? new StreamContent(encrypted) : null,
            ToMemory(summary.SummaryInformation),
            summary.DocumentSummaryInformation,
            presentation.PptSource?.Parts,
            EncryptedSummary: ToMemory(summary.EncryptedSummary));
    }

    // A null that is converted to the memory gives an empty stream and not none, in a conditional expression too.
    private static ReadOnlyMemory<byte>? ToMemory(byte[]? content)
    {
        return content is null ? default(ReadOnlyMemory<byte>?) : new ReadOnlyMemory<byte>(content);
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

/// <summary>What a planned save adds to the options of the format.</summary>
/// <param name="Losses">Receives what the writers cannot write.</param>
/// <param name="Forms">What stands for the shapes without records.</param>
internal sealed record PptWriteRequest(PptWriteLosses Losses, FrameForms Forms)
{
    /// <summary>Gets the slides to write, in their order, or <see langword="null"/> for all.</summary>
    internal IReadOnlyList<Slide>? Slides { get; init; }

    /// <summary>Gets the properties to write, or <see langword="null"/> for those of the presentation.</summary>
    internal DocumentProperties? Properties { get; init; }

    /// <summary>Gets a value indicating whether the password of the presentation encrypts the parts. A preview has no use for that.</summary>
    internal bool Encrypts { get; init; } = true;

    /// <summary>Gets the signature that the VBA project gets, or <see langword="null"/>. A preview asks for none: it does not use a private key.</summary>
    internal VbaSignatureRequest? VbaSignature { get; init; }
}
