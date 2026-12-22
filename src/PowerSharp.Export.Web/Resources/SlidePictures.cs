// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Web;

/// <summary>A picture that a shape draws.</summary>
/// <param name="Image">The picture.</param>
/// <param name="Transform">Maps the unit square to the page.</param>
/// <param name="SourceRect">The part of it that is drawn.</param>
internal readonly record struct DrawnPicture(ImageResource Image, Matrix3x2 Transform, RectangleF SourceRect);

/// <summary>
/// Reads from the scene of a slide what each of its shapes draws (T30.09.02): which shapes are on the page at all, and which are one picture and nothing else, apart
/// from an outline.
/// </summary>
internal sealed class SlidePictures
{
    private const int MaxDepth = 64;
    private const string ShapeStep = "/shape:";
    private const string TextStep = "/text";

    private readonly DisplayList _page;
    private readonly Dictionary<string, Drawing> _shapes = new(StringComparer.Ordinal);
    private readonly List<string> _elements = [];

    /// <summary>Reads a page.</summary>
    /// <param name="page">The commands of the page, with element markers.</param>
    public SlidePictures(DisplayList page)
    {
        _page = page;
        Read(page.Commands, page.Payloads, Matrix3x2.Identity, 0);
    }

    /// <summary>Tells whether a shape is on the page.</summary>
    public bool IsOnPage(string reference)
    {
        return _shapes.ContainsKey(reference);
    }

    /// <summary>Gets the picture that a shape consists of.</summary>
    /// <param name="reference">The ref of the shape.</param>
    /// <returns>The picture, or <see langword="null"/> when the shape draws something else or more.</returns>
    public DrawnPicture? Find(string reference)
    {
        return _shapes.TryGetValue(reference, out Drawing? drawing) && !drawing.HasMore ? drawing.Picture : null;
    }

    private void Read(ReadOnlySpan<Command> commands, CommandPayloads payloads, Matrix3x2 start, int depth)
    {
        var saved = new Stack<Matrix3x2>();
        Matrix3x2 current = start;
        foreach (Command command in commands)
        {
            switch (command.Opcode)
            {
                case Opcode.BeginElement:
                    Begin(command.AsBeginElement(payloads).ElementRef);
                    break;
                case Opcode.EndElement:
                    _elements.RemoveAt(_elements.Count - 1);
                    break;
                case Opcode.PushTransform:
                    saved.Push(current);
                    current = command.AsPushTransform(payloads).Transform * current;
                    break;
                case Opcode.PopTransform:
                    current = saved.Count > 0 ? saved.Pop() : start;
                    break;
                case Opcode.DrawImage:
                    DrawImageView image = command.AsDrawImage(payloads);
                    Draw(new DrawnPicture(_page.Resources[image.Image] as ImageResource ?? throw new InvalidOperationException("The page draws an image that is no resource of it."), image.Transform * current, image.SourceRect));
                    break;
                case Opcode.DrawList when depth < MaxDepth:
                    DrawListView view = command.AsDrawList(payloads);
                    SubList list = _page.Resources.SubLists[view.SubList];
                    Read(list.Commands, list.Payloads, view.Transform * current, depth + 1);
                    break;
                case Opcode.FillPath or Opcode.DrawGlyphRun or Opcode.DrawList:
                    if (Current is { } drawing)
                    {
                        drawing.HasMore = true;
                    }

                    break;
                default:
                    break;
            }
        }
    }

    private Drawing? Current => _elements.Count > 0 && _shapes.TryGetValue(_elements[^1], out Drawing? drawing) ? drawing : null;

    // What is drawn belongs to the shape whose element, or the element of whose text, is around it.
    private void Begin(string reference)
    {
        int text = reference.IndexOf(TextStep, StringComparison.Ordinal);
        string shape = text < 0 ? reference : reference[..text];
        _elements.Add(shape);
        if (shape.Contains(ShapeStep, StringComparison.Ordinal))
        {
            _ = _shapes.TryAdd(shape, new Drawing());
        }
    }

    private void Draw(DrawnPicture picture)
    {
        if (Current is not { } drawing)
        {
            return;
        }

        drawing.HasMore |= drawing.Picture is not null;
        drawing.Picture ??= picture;
    }

    private sealed class Drawing
    {
        public DrawnPicture? Picture { get; set; }

        public bool HasMore { get; set; }
    }
}
