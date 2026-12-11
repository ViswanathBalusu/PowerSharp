// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;

namespace PowerSharp.Graphics.Debug;

/// <summary>
/// One comparison of two display lists for <see cref="DisplayListComparer"/> (spec 03 section 9, FR-DLS-094): it walks both lists in step,
/// the page description first and then the commands, and stops at the first difference. One instance compares one pair of lists; it is
/// not thread-safe.
/// </summary>
/// <remarks>
/// <para>
/// A value is compared at the resolution of the text format, so <see cref="PsdlNumber.SameNumber"/> decides every float. Resources are matched
/// by use: the first time a command of the first list uses a resource while the command of the second list uses another, the two are paired
/// (and their contents compared); later uses must find the same pair again. That is the condition under which the two lists have the same
/// text, because the text names a resource by the order of its first use.
/// </para>
/// <para>
/// The field of a difference is the stack of the segments entered so far plus a final leaf. A comparison method pushes a segment, compares and
/// pops it only when it succeeded, so that after a failure the stack still names the place; the sub-list that a failing command is in gets its
/// scope path written into the segment that entered it once that path is known.
/// </para>
/// </remarks>
internal sealed partial class DisplayListComparison
{
    private const int MaxNesting = 512;

    private const int TransformScope = 0;
    private const int ClipScope = 1;
    private const int LayerScope = 2;
    private const int TagScope = 3;
    private const int ArtifactScope = 4;
    private const int ElementScope = 5;
    private const int ScopeKindCount = 6;

    private static readonly string[] s_scopeNames = ["transform", "clip", "layer", "tag", "artifact", "element"];

    private readonly DisplayList _left;
    private readonly DisplayList _right;
    private readonly List<FieldSegment> _fields = [];
    private readonly ResourceMap _paths;
    private readonly ResourceMap _paints;
    private readonly ResourceMap _strokes;
    private readonly ResourceMap _images;
    private readonly ResourceMap _glyphRuns;
    private readonly ResourceMap _subLists;
    private readonly ResourceMap _links;
    private readonly ResourceMap _tags;

    private int _nesting;
    private string _leaf = string.Empty;
    private string _leftValue = string.Empty;
    private string _rightValue = string.Empty;
    private string _scopePath = string.Empty;
    private int _commandIndex = -1;

    internal DisplayListComparison(DisplayList left, DisplayList right)
    {
        _left = left;
        _right = right;
        _paths = new ResourceMap("path", left.Resources.PathCount, right.Resources.PathCount);
        _paints = new ResourceMap("paint", left.Resources.PaintCount, right.Resources.PaintCount);
        _strokes = new ResourceMap("stroke", left.Resources.StrokeCount, right.Resources.StrokeCount);
        _images = new ResourceMap("img", left.Resources.ImageCount, right.Resources.ImageCount);
        _glyphRuns = new ResourceMap("run", left.Resources.GlyphRunCount, right.Resources.GlyphRunCount);
        _subLists = new ResourceMap("sub", left.Resources.SubListCount, right.Resources.SubListCount);
        _links = new ResourceMap("link", left.Resources.LinkCount, right.Resources.LinkCount);
        _tags = new ResourceMap("tag", left.Resources.TagCount, right.Resources.TagCount);
    }

    internal DisplayListDifference? Run()
    {
        if (CompareHeader() && CompareStream(_left.Commands, _left.Payloads, _right.Commands, _right.Payloads, -1))
        {
            return null;
        }

        return new DisplayListDifference(_scopePath, _commandIndex, ComposeField(), _leftValue, _rightValue);
    }

    // ------------------------------------------------------------------ header

    private bool CompareHeader()
    {
        PageInfo a = _left.Info;
        PageInfo b = _right.Info;
        return Name(a.Kind, b.Kind, "info.kind")
            && Int(a.Index, b.Index, "info.index")
            && Str(a.Label, b.Label, "info.label")
            && Str(a.Language, b.Language, "info.language")
            && Str(a.SourceElementRef, b.SourceElementRef, "info.sourceElementRef")
            && Size(_left.PageSize, _right.PageSize, "pageSize")
            && OptionalColor(_left.Background, _right.Background, "background");
    }

    // ------------------------------------------------------------------ command streams

    // Compares two command streams (the page or a sub-list). markerPos is the position in _fields of the segment that entered a sub-list
    // (the scope path of a failure is written there), or -1 for the page.
    private bool CompareStream(
        ReadOnlySpan<Command> left,
        CommandPayloads leftPayloads,
        ReadOnlySpan<Command> right,
        CommandPayloads rightPayloads,
        int markerPos)
    {
        Enter();
        var frames = new List<ScopeFrame> { new(-1, 0) };
        int common = Math.Min(left.Length, right.Length);
        for (int i = 0; i < common; i++)
        {
            if (!CompareCommand(left[i], leftPayloads, right[i], rightPayloads))
            {
                return FailAt(frames, i, markerPos);
            }

            Track(frames, left[i].Opcode);
        }

        if (left.Length != right.Length)
        {
            Command extra = left.Length > right.Length ? left[common] : right[common];
            string extraName = extra.Opcode.ToString();
            if (left.Length > right.Length)
            {
                Fail("opcode", extraName, "(none)");
            }
            else
            {
                Fail("opcode", "(none)", extraName);
            }

            return FailAt(frames, common, markerPos);
        }

        Leave();
        return true;
    }

    private bool CompareCommand(Command a, CommandPayloads pa, Command b, CommandPayloads pb)
    {
        if (a.Opcode != b.Opcode)
        {
            return Fail("opcode", a.Opcode.ToString(), b.Opcode.ToString());
        }

        switch (a.Opcode)
        {
            case Opcode.PushTransform:
                return Matrix(a.AsPushTransform(pa).Transform, b.AsPushTransform(pb).Transform, "transform");

            case Opcode.PushClip:
                {
                    PushClipView x = a.AsPushClip();
                    PushClipView y = b.AsPushClip();
                    return PathRef(x.Path, y.Path, "path")
                        && Name(x.FillRule, y.FillRule, "fillRule")
                        && Flag(x.Antialias, y.Antialias, "antialias");
                }

            case Opcode.PushClipGlyphs:
                return RunRef(a.AsPushClipGlyphs().GlyphRun, b.AsPushClipGlyphs().GlyphRun, "glyphRun");

            case Opcode.PushLayer:
                return Layer(a.AsPushLayer(pa).Parameters, b.AsPushLayer(pb).Parameters);

            case Opcode.FillPath:
                {
                    FillPathView x = a.AsFillPath();
                    FillPathView y = b.AsFillPath();
                    return PathRef(x.Path, y.Path, "path")
                        && PaintRef(x.Paint, y.Paint, "paint")
                        && Name(x.FillRule, y.FillRule, "fillRule");
                }

            case Opcode.StrokePath:
                {
                    StrokePathView x = a.AsStrokePath();
                    StrokePathView y = b.AsStrokePath();
                    return PathRef(x.Path, y.Path, "path")
                        && StrokeRef(x.Stroke, y.Stroke, "stroke")
                        && PaintRef(x.Paint, y.Paint, "paint");
                }

            case Opcode.DrawImage:
                {
                    DrawImageView x = a.AsDrawImage(pa);
                    DrawImageView y = b.AsDrawImage(pb);
                    return ImageRef(x.Image, y.Image, "image")
                        && Matrix(x.Transform, y.Transform, "transform")
                        && Rect(x.SourceRect, y.SourceRect, "sourceRect")
                        && Name(x.Interpolation, y.Interpolation, "interpolation")
                        && Num(x.Opacity, y.Opacity, "opacity");
                }

            case Opcode.DrawGlyphRun:
                {
                    DrawGlyphRunView x = a.AsDrawGlyphRun(pa);
                    DrawGlyphRunView y = b.AsDrawGlyphRun(pb);
                    return RunRef(x.GlyphRun, y.GlyphRun, "glyphRun")
                        && OptionalPaintRef(x.FillPaint, y.FillPaint, "fillPaint")
                        && OptionalStrokeRef(x.Stroke, y.Stroke, "stroke")
                        && OptionalPaintRef(x.StrokePaint, y.StrokePaint, "strokePaint");
                }

            case Opcode.DrawList:
                {
                    DrawListView x = a.AsDrawList(pa);
                    DrawListView y = b.AsDrawList(pb);
                    return SubListRef(x.SubList, y.SubList, "subList") && Matrix(x.Transform, y.Transform, "transform");
                }

            case Opcode.BeginTag:
                return TagRef(a.AsBeginTag().Tag, b.AsBeginTag().Tag, "tag");

            case Opcode.BeginArtifact:
                return Name(a.AsBeginArtifact().Kind, b.AsBeginArtifact().Kind, "kind");

            case Opcode.Link:
                {
                    LinkView x = a.AsLink();
                    LinkView y = b.AsLink();
                    return PathRef(x.Region, y.Region, "region") && LinkRef(x.Target, y.Target, "target");
                }

            case Opcode.BeginElement:
                return Str(a.AsBeginElement(pa).ElementRef, b.AsBeginElement(pb).ElementRef, "elementRef");

            default:
                // The pops and ends carry no fields.
                return true;
        }
    }

    // ------------------------------------------------------------------ layers

    private bool Layer(LayerParams a, LayerParams b)
    {
        Push("layer");
        if (!(Num(a.Opacity, b.Opacity, "opacity")
            && Name(a.Blend, b.Blend, "blend")
            && Name(a.Composite, b.Composite, "composite")
            && Flag(a.Isolated, b.Isolated, "isolated")
            && OptionalPathRef(a.ClipPathId, b.ClipPathId, "clipPath")
            && MaskFields(a.Mask, b.Mask)
            && OptionalRect(a.Bounds, b.Bounds, "bounds")
            && LayerEffects(a.Effects, b.Effects)))
        {
            return false;
        }

        Pop();
        return true;
    }

    private bool MaskFields(SoftMask? a, SoftMask? b)
    {
        if (a is null || b is null)
        {
            return (a is null && b is null)
                || Fail("mask", a is null ? "none" : "a soft mask", b is null ? "none" : "a soft mask");
        }

        Push("mask");
        if (!(Name(a.Kind, b.Kind, "kind")
            && SubListRef(a.SubList, b.SubList, "subList")
            && OptionalColor(a.BackdropColor, b.BackdropColor, "backdropColor")
            && Flag(a.HasTransferTable, b.HasTransferTable, "hasTransferTable")
            && Bytes(a.TransferTable, b.TransferTable, "transferTable")))
        {
            return false;
        }

        Pop();
        return true;
    }

    // ------------------------------------------------------------------ the stack of fields

    private void Push(string name)
    {
        _fields.Add(new FieldSegment(name, -1, null));
    }

    private void Push(string name, int index)
    {
        _fields.Add(new FieldSegment(name, index, null));
    }

    private void Pop()
    {
        _fields.RemoveAt(_fields.Count - 1);
    }

    // Records the difference; the place is the stack of fields and the leaf. Always returns false so a check can end with it.
    private bool Fail(string leaf, string leftValue, string rightValue)
    {
        _leaf = leaf;
        _leftValue = leftValue;
        _rightValue = rightValue;
        return false;
    }

    private string ComposeField()
    {
        var text = new StringBuilder();
        foreach (FieldSegment segment in _fields)
        {
            if (text.Length != 0)
            {
                text.Append('.');
            }

            text.Append(segment.Name);
            if (segment.Index >= 0)
            {
                text.Append('[').Append(segment.Index.ToString(CultureInfo.InvariantCulture)).Append(']');
            }

            if (segment.SubPath is not null)
            {
                text.Append('(').Append(segment.SubPath).Append(')');
            }
        }

        if (_leaf.Length != 0)
        {
            if (text.Length != 0)
            {
                text.Append('.');
            }

            text.Append(_leaf);
        }

        return text.ToString();
    }

    // ------------------------------------------------------------------ scopes

    private static void Track(List<ScopeFrame> frames, Opcode opcode)
    {
        int kind = OpeningKind(opcode);
        if (kind >= 0)
        {
            ScopeFrame parent = frames[^1];
            frames.Add(new ScopeFrame(kind, parent.Children[kind]++));
        }
        else if (IsClosing(opcode) && frames.Count > 1)
        {
            frames.RemoveAt(frames.Count - 1);
        }
    }

    private static int OpeningKind(Opcode opcode)
    {
        return opcode switch
        {
            Opcode.PushTransform => TransformScope,
            Opcode.PushClip or Opcode.PushClipGlyphs => ClipScope,
            Opcode.PushLayer => LayerScope,
            Opcode.BeginTag => TagScope,
            Opcode.BeginArtifact => ArtifactScope,
            Opcode.BeginElement => ElementScope,
            _ => -1,
        };
    }

    private static bool IsClosing(Opcode opcode)
    {
        return opcode is Opcode.PopTransform or Opcode.PopClip or Opcode.PopLayer or Opcode.EndTag or Opcode.EndArtifact or Opcode.EndElement;
    }

    // Writes the place of the failure of the command at index into the page (markerPos < 0) or into the segment that entered the sub-list.
    private bool FailAt(List<ScopeFrame> frames, int index, int markerPos)
    {
        var path = new StringBuilder();
        for (int i = 1; i < frames.Count; i++)
        {
            path.Append(s_scopeNames[frames[i].Kind]).Append('[').Append(frames[i].Ordinal.ToString(CultureInfo.InvariantCulture)).Append("]/");
        }

        path.Append('#').Append(index.ToString(CultureInfo.InvariantCulture));
        if (markerPos >= 0)
        {
            FieldSegment marker = _fields[markerPos];
            _fields[markerPos] = marker with { SubPath = path.ToString() };
        }
        else
        {
            _scopePath = path.ToString();
            _commandIndex = index;
        }

        return false;
    }

    private void Enter()
    {
        if (++_nesting > MaxNesting)
        {
            throw new InvalidOperationException("The resources of the display list refer to one another in a chain that is too long or a cycle, so it cannot be compared.");
        }
    }

    private void Leave()
    {
        _nesting--;
    }

    private readonly record struct FieldSegment(string Name, int Index, string? SubPath);

    private sealed class ScopeFrame
    {
        internal ScopeFrame(int kind, int ordinal)
        {
            Kind = kind;
            Ordinal = ordinal;
        }

        internal int Kind { get; }

        internal int Ordinal { get; }

        // How many scopes of each kind have been opened directly inside this one.
        internal int[] Children { get; } = new int[ScopeKindCount];
    }
}
