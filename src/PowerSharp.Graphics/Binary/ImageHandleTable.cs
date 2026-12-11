// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Graphics.Binary;

/// <summary>
/// The image handles of one display list: the opaque <c>u32</c> that the binary form stores for each image resource, and the way back
/// from a handle to the <see cref="ImageResource"/> when the native rasterizer asks for pixels through the callback table
/// (docs/formats/psdl.md section 8, FR-DLS-084).
/// </summary>
/// <remarks>
/// <para>
/// The native side never decodes images. It names an image by its handle in <c>get_image(user, handle, target_width, target_height, out)</c>,
/// and the managed side answers with <see cref="IImageMaterializer.Materialize"/> for the resource that <see cref="TryGetImage"/> returns.
/// The handles are a property of the encoding, not of the list: keep the table that was passed to <see cref="PsdlWriter"/> (or create the
/// default one again, which gives the same handles) for as long as the encoded bytes are rendered.
/// </para>
/// <para>
/// <see cref="Create(DisplayList)"/> numbers the images by their <see cref="ImageId"/> (image <c>i</c> has handle <c>i</c>), so the bytes of
/// a file depend only on the list; it is what <see cref="PsdlWriter"/> uses when no table is given and what the golden files use.
/// <see cref="Create(DisplayList, ReadOnlySpan{uint})"/> takes handles that the caller chooses, for example the keys of a cache that
/// outlives one page; the bytes then depend on those handles too.
/// </para>
/// <para>A table never changes after it is created, so any number of threads may read it at once.</para>
/// </remarks>
public sealed class ImageHandleTable
{
    private readonly ImageResource[] _images;

    // Null when handle i is image i; otherwise handle -> ImageId index.
    private readonly uint[]? _handles;
    private readonly Dictionary<uint, int>? _byHandle;

    private ImageHandleTable(DisplayList list, ImageResource[] images, uint[]? handles, Dictionary<uint, int>? byHandle)
    {
        List = list;
        _images = images;
        _handles = handles;
        _byHandle = byHandle;
    }

    /// <summary>Gets the number of images, which is the number of entries of the image table of the list.</summary>
    public int Count => _images.Length;

    /// <summary>Gets the display list whose images the table numbers.</summary>
    internal DisplayList List { get; }

    /// <summary>Creates the table that gives image <c>i</c> of a display list the handle <c>i</c>.</summary>
    /// <param name="list">The display list.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="list"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The image table of the list holds an entry that is not an <see cref="ImageResource"/>.</exception>
    public static ImageHandleTable Create(DisplayList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        return new ImageHandleTable(list, ImagesOf(list), null, null);
    }

    /// <summary>Creates a table with handles that the caller chooses.</summary>
    /// <param name="list">The display list.</param>
    /// <param name="handles">One handle per image of the list, in <see cref="ImageId"/> order; every handle is different. The span is copied.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="list"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="handles"/> does not have one entry per image, two entries are equal, or the image table of the list holds an entry
    /// that is not an <see cref="ImageResource"/>.
    /// </exception>
    public static ImageHandleTable Create(DisplayList list, ReadOnlySpan<uint> handles)
    {
        ArgumentNullException.ThrowIfNull(list);
        ImageResource[] images = ImagesOf(list);
        if (handles.Length != images.Length)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"There are {handles.Length} handles for the {images.Length} images of the display list; pass one per image."),
                nameof(handles));
        }

        var byHandle = new Dictionary<uint, int>(handles.Length);
        for (int i = 0; i < handles.Length; i++)
        {
            if (!byHandle.TryAdd(handles[i], i))
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"Images {byHandle[handles[i]]} and {i} have the same handle {handles[i]}; every image needs its own handle."),
                    nameof(handles));
            }
        }

        return new ImageHandleTable(list, images, handles.ToArray(), byHandle);
    }

    /// <summary>Gets the handle of an image.</summary>
    /// <param name="image">The ID of the image in the display list of the table.</param>
    /// <returns>The handle that the binary form stores for the image.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="image"/> is outside the image table.</exception>
    public uint GetHandle(ImageId image)
    {
        if ((uint)image.Index >= (uint)_images.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(image), image.Index, "The image ID is outside the image table of the display list.");
        }

        return _handles is null ? (uint)image.Index : _handles[image.Index];
    }

    /// <summary>Gets the image that a handle stands for.</summary>
    /// <param name="handle">A handle of the binary form, as the <c>get_image</c> callback receives it.</param>
    /// <param name="image">The image, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the handle belongs to an image of the table.</returns>
    public bool TryGetImage(uint handle, [NotNullWhen(true)] out ImageResource? image)
    {
        int index;
        if (_byHandle is null)
        {
            if (handle >= (uint)_images.Length)
            {
                image = null;
                return false;
            }

            index = (int)handle;
        }
        else if (!_byHandle.TryGetValue(handle, out index))
        {
            image = null;
            return false;
        }

        image = _images[index];
        return true;
    }

    private static ImageResource[] ImagesOf(DisplayList list)
    {
        ReadOnlySpan<object> entries = list.Resources.Images.AsSpan();
        var images = new ImageResource[entries.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            images[i] = entries[i] as ImageResource ?? throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Image {i} of the display list is not an ImageResource, so it has no handle."),
                nameof(list));
        }

        return images;
    }
}
