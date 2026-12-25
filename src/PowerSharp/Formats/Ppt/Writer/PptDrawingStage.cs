// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Vba;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>Writes the pictures, links and actions of the drawings and texts (FR-PPT-325, FR-PPT-326, FR-PPT-329). The stages of media, objects, animations and transitions build on it.</summary>
internal class PptDrawingStage : PptContentStage
{
    private readonly BlipStoreWriter _pictures;
    private readonly ExternalObjectWriter _objects = new();
    private readonly ActionWriter _actions;
    private readonly MediaWriter _media;
    private readonly OleWriter _ole;
    private readonly PageAnimationWriter _animation;
    private readonly Dictionary<ModelNode, uint> _ids = new(ReferenceEqualityComparer.Instance);

    /// <summary>Initializes a new instance of the <see cref="PptDrawingStage"/> class.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options of the save.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="services">Converts the pictures that the format has no form for, or <see langword="null"/> for nothing.</param>
    /// <param name="losses">Receives what the writers cannot write, or <see langword="null"/> for the diagnostics of the scope.</param>
    /// <param name="vbaSignature">The signature that the VBA project gets, or <see langword="null"/> for none.</param>
    internal PptDrawingStage(
        Presentation presentation, PptSaveOptions options, OperationScope scope, LayoutServices? services = null, PptWriteLosses? losses = null, VbaSignatureRequest? vbaSignature = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        losses ??= new PptWriteLosses(scope.Diagnostics);
        _pictures = new BlipStoreWriter(presentation, options, scope, services ?? LayoutServices.None, losses);
        _actions = new ActionWriter(_objects, losses);
        _media = new MediaWriter(_objects, options.MediaLinks, losses);
        _ole = new OleWriter(presentation, _objects, options, scope, vbaSignature);
        _animation = new PageAnimationWriter(presentation, options, _objects, scope.Diagnostics);
    }

    /// <inheritdoc />
    internal override int? GetBulletPicture(ImageReference picture)
    {
        return _pictures.AddBullet(picture);
    }

    /// <inheritdoc />
    internal override uint AddPicture(Blip blip)
    {
        return _pictures.Add(blip);
    }

    /// <inheritdoc />
    internal override uint AddPicture(ReadOnlyMemory<byte> picture)
    {
        return _pictures.Add(picture);
    }

    /// <inheritdoc />
    internal override uint AddPattern(PresetPattern pattern)
    {
        return _pictures.Add(pattern);
    }

    /// <inheritdoc />
    internal override IBlobSource? GetPictureStream()
    {
        return _pictures.GetPictureStream();
    }

    /// <inheritdoc />
    internal override bool WriteInteractiveInfo(RecordWriter writer, Hyperlink link, bool isHover)
    {
        return _actions.Write(writer, link, isHover);
    }

    /// <inheritdoc />
    internal override uint AddObject(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (shape is not (MediaFrame or OleObjectFrame))
        {
            return 0;
        }

        if (!_ids.TryGetValue(shape, out uint id))
        {
            id = shape is MediaFrame media ? _media.Add(media) : _ole.Add((OleObjectFrame)shape);
            _ids.Add(shape, id);
        }

        return id;
    }

    /// <inheritdoc />
    internal override uint AddControl(ActiveXControl control, PptPageEntry page)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(page);
        if (!_ids.TryGetValue(control, out uint id))
        {
            id = _ole.Add(control, page.RecordId);
            _ids.Add(control, id);
        }

        return id;
    }

    /// <inheritdoc />
    internal override void AllocateStorages(Func<PersistObjectKind, uint> allocate)
    {
        _ole.Allocate(allocate);
    }

    /// <inheritdoc />
    internal override void WriteStorages(PersistWriter persist, RecordWriter writer)
    {
        _ole.WriteStorages(persist, writer);
    }

    /// <inheritdoc />
    internal override void WriteInformation(RecordWriter writer)
    {
        _ole.WriteInformation(writer);
    }

    /// <inheritdoc />
    internal override void WriteDrawing(RecordWriter writer, PptPageEntry page, PptWriteContext context)
    {
        // The pages come first, so the slides that links lead to are known from here on.
        _actions.Context ??= context;
        _animation.Context ??= context;
        base.WriteDrawing(writer, page, context);
    }

    /// <inheritdoc/>
    internal override void WriteShapeRecords(RecordWriter writer, Shape shape, PptPageEntry page)
    {
        _animation.WriteShape(writer, shape, page);
    }

    /// <inheritdoc/>
    internal override bool FillShowInfo(Span<byte> body, PptPageEntry page)
    {
        return _animation.FillShowInfo(body, page);
    }

    /// <inheritdoc />
    internal override void WritePageRecords(RecordWriter writer, PptPageEntry page)
    {
        _animation.WriteRoundTrip(writer, page);
    }

    /// <inheritdoc/>
    internal override bool HasPageExtensions(PptPageEntry page)
    {
        return PageAnimationWriter.HasTiming(page);
    }

    /// <inheritdoc/>
    internal override void WritePageExtensions(RecordWriter writer, PptPageEntry page)
    {
        _animation.WriteTiming(writer, page);
    }

    /// <inheritdoc />
    internal override void WriteDocumentExtensions9(RecordWriter writer)
    {
        _pictures.WriteBullets(writer);
        _actions.WriteScreenTips(writer);
    }

    /// <inheritdoc />
    internal override void WriteExternalObjects(RecordWriter writer)
    {
        _objects.WriteList(writer);
    }

    /// <inheritdoc />
    internal override void WriteSounds(RecordWriter writer)
    {
        _objects.WriteSounds(writer);
    }

    /// <inheritdoc />
    internal override void WritePictures(RecordWriter writer)
    {
        _pictures.WriteStore(writer);
    }
}
