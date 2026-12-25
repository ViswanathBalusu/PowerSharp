// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// One analysis run of <see cref="FallbackPlanner.Plan"/>: it reads the command stream of the page and of every sub-list the page
/// reaches once, with a stack of the open scopes, and collects the entries of the constructs that need a missing capability.
/// </summary>
/// <remarks>
/// A ref struct so that the open-scope stack is rented from the array pool and handed back, and so that a run allocates nothing
/// until it finds an entry.
/// </remarks>
internal ref struct FallbackScan
{
    private readonly DisplayList _list;
    private readonly BackendCapabilities _missing;
    private List<FallbackEntry>? _entries;
    private byte[]? _reached;
    private byte[]? _blendMemo;
    private byte[]? _compositeMemo;
    private Frame[]? _frames;
    private int _depth;
    private SubListId? _scope;

    public FallbackScan(DisplayList list, BackendCapabilities missing)
    {
        _list = list;
        _missing = missing;
        _entries = null;
        _reached = null;
        _blendMemo = null;
        _compositeMemo = null;
        _frames = null;
        _depth = 0;
        _scope = null;
    }

    public FallbackPlan Run(BackendCapabilities capabilities)
    {
        try
        {
            ScanStream(_list.Commands, _list.Payloads, null);

            // A sub-list refers to lower IDs only, so scanning the reached sub-lists from the highest ID down reaches all of them.
            if (_reached is { } reached)
            {
                for (int id = Math.Min(reached.Length, _list.Resources.SubListCount) - 1; id >= 0; id--)
                {
                    if (reached[id] != 0)
                    {
                        var subListId = new SubListId(id);
                        SubList subList = _list.Resources.SubLists[subListId];
                        ScanStream(subList.Commands, subList.Payloads, subListId);
                    }
                }
            }

            return Finish(capabilities);
        }
        finally
        {
            if (_frames is { } frames)
            {
                ArrayPool<Frame>.Shared.Return(frames);
                _frames = null;
            }
        }
    }

    private void ScanStream(ReadOnlySpan<Command> commands, CommandPayloads payloads, SubListId? scope)
    {
        _depth = 0;
        _scope = scope;
        for (int i = 0; i < commands.Length; i++)
        {
            Command command = commands[i];
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                case Opcode.PushClip:
                case Opcode.BeginElement:
                    Push(false, 0);
                    break;
                case Opcode.PopTransform:
                case Opcode.PopClip:
                case Opcode.EndElement:
                case Opcode.EndTag:
                case Opcode.EndArtifact:
                    Pop(i);
                    break;
                case Opcode.PushClipGlyphs:
                    PushWithEntry(scope, i, BackendCapabilities.TextAsGlyphs);
                    break;
                case Opcode.BeginTag:
                case Opcode.BeginArtifact:
                    PushWithEntry(scope, i, BackendCapabilities.StructureTags);
                    break;
                case Opcode.PushLayer:
                    PushLayer(command.AsPushLayer(payloads).Parameters, scope, i);
                    break;
                case Opcode.PopLayer:
                    PopLayer(i);
                    break;
                case Opcode.FillPath:
                    CheckPaint(command.AsFillPath().Paint, scope, i);
                    break;
                case Opcode.StrokePath:
                    CheckPaint(command.AsStrokePath().Paint, scope, i);
                    break;
                case Opcode.DrawGlyphRun:
                    DrawGlyphRun(command.AsDrawGlyphRun(payloads), scope, i);
                    break;
                case Opcode.DrawList:
                    DrawList(command.AsDrawList(payloads).SubList);
                    break;
                case Opcode.DrawImage:
                    MarkContent(command.AsDrawImage(payloads).Image);
                    break;
                case Opcode.Link:
                    Add(scope, i, i, BackendCapabilities.Links);
                    break;
                default:
                    break;
            }
        }
    }

    // ------------------------------------------------------------------ layers

    private void PushLayer(in LayerParams layer, SubListId? scope, int index)
    {
        int nearestIsolated = NearestIsolatedAncestor();
        if (layer.Blend != BlendMode.Normal && nearestIsolated >= 0)
        {
            // The group result blends with the backdrop of the nearest isolated ancestor, so that ancestor needs isolation.
            _frames![nearestIsolated].HasBlend = true;
        }

        if (layer.Mask is { } mask)
        {
            MarkReached(mask.SubList);
        }

        if (layer.Composite != CompositeOperator.SourceOver && (_missing & BackendCapabilities.CompositeOperators) != 0 && nearestIsolated >= 0)
        {
            // The operator reads the backdrop of the layer, which is the content of the nearest isolated ancestor group; that group
            // is the island (FR-DLS-079), listed when it closes.
            _frames![nearestIsolated].HasComposite = true;
        }

        int first = Count;
        if (layer.Blend != BlendMode.Normal)
        {
            Add(scope, index, index, BackendCapabilities.BlendModes);
        }

        if (layer.Composite != CompositeOperator.SourceOver && nearestIsolated < 0)
        {
            // No isolated ancestor: the operator reads the page, so the island is the layer and its backdrop region.
            Add(scope, index, index, BackendCapabilities.CompositeOperators, FallbackRule.BackdropIsland);
        }

        if (layer.Mask is not null)
        {
            Add(scope, index, index, BackendCapabilities.SoftMasks);
        }

        if (layer.Effects is { IsEmpty: false })
        {
            Add(scope, index, index, BackendCapabilities.Effects);
        }

        EnsureFrame();
        _frames![_depth++] = new Frame
        {
            Isolated = layer.Isolated,
            NearestIsolated = nearestIsolated,
            FirstEntry = first,
            EntryCount = Count - first,
            OpenIndex = index,
        };
    }

    private void PopLayer(int index)
    {
        if (_depth == 0)
        {
            return;
        }

        Frame frame = _frames![--_depth];
        CloseEntries(frame, index);
        if (frame.Isolated && frame.HasBlend)
        {
            // Isolation changes a pixel only when a blend mode inside the group would otherwise reach the backdrop, which is known
            // at the end of the group. The entry is listed in plan order when the plan is finished.
            Add(_scope, frame.OpenIndex, index, BackendCapabilities.Isolation);
        }

        if (frame.Isolated && frame.HasComposite)
        {
            // A composite operator inside the group reads the content of the group: the group is the island, with no backdrop.
            Add(_scope, frame.OpenIndex, index, BackendCapabilities.CompositeOperators);
        }
    }

    private void DrawList(SubListId subList)
    {
        MarkReached(subList);
        if ((_missing & (BackendCapabilities.Isolation | BackendCapabilities.CompositeOperators)) != 0)
        {
            int nearest = NearestIsolatedAncestor();
            if (nearest >= 0)
            {
                if ((_missing & BackendCapabilities.Isolation) != 0 && SubListUsesBlend(subList.Index))
                {
                    _frames![nearest].HasBlend = true;
                }

                if ((_missing & BackendCapabilities.CompositeOperators) != 0 && SubListExposesComposite(subList.Index))
                {
                    _frames![nearest].HasComposite = true;
                }
            }
        }
    }

    // The nearest isolated group among the open scopes, or -1.
    private readonly int NearestIsolatedAncestor()
    {
        if (_depth == 0)
        {
            return -1;
        }

        ref readonly Frame top = ref _frames![_depth - 1];
        return top.Isolated ? _depth - 1 : top.NearestIsolated;
    }

    // Whether a sub-list, or a sub-list it draws, contains a layer with a blend mode other than Normal. Deliberately
    // conservative: a blend inside an isolated group of the sub-list counts too. Sub-lists are acyclic, so the recursion ends.
    private bool SubListUsesBlend(int id)
    {
        int count = _list.Resources.SubListCount;
        if ((uint)id >= (uint)count)
        {
            return false;
        }

        _blendMemo ??= new byte[count];
        if (_blendMemo[id] != 0)
        {
            return _blendMemo[id] == 2;
        }

        _blendMemo[id] = 1;
        SubList subList = _list.Resources.SubLists[new SubListId(id)];
        ReadOnlySpan<Command> commands = subList.Commands;
        bool uses = false;
        for (int i = 0; i < commands.Length && !uses; i++)
        {
            Command command = commands[i];
            if (command.Opcode == Opcode.PushLayer)
            {
                uses = command.AsPushLayer(subList.Payloads).Parameters.Blend != BlendMode.Normal;
            }
            else if (command.Opcode == Opcode.DrawList)
            {
                uses = SubListUsesBlend(command.AsDrawList(subList.Payloads).SubList.Index);
            }
        }

        _blendMemo[id] = uses ? (byte)2 : (byte)1;
        return uses;
    }

    // Whether a sub-list, drawn into a group, has a layer with a composite operator that is not inside an isolated group of the
    // sub-list itself, so that the operator reads the content of the group that draws the sub-list. A sub-list it draws counts
    // when it is drawn outside such a group. Sub-lists are acyclic, so the recursion ends.
    private bool SubListExposesComposite(int id)
    {
        int count = _list.Resources.SubListCount;
        if ((uint)id >= (uint)count)
        {
            return false;
        }

        _compositeMemo ??= new byte[count];
        if (_compositeMemo[id] != 0)
        {
            return _compositeMemo[id] == 2;
        }

        _compositeMemo[id] = 1;
        SubList subList = _list.Resources.SubLists[new SubListId(id)];
        ReadOnlySpan<Command> commands = subList.Commands;
        var scopes = new List<bool>();
        int isolated = 0;
        bool exposes = false;
        for (int i = 0; i < commands.Length && !exposes; i++)
        {
            Command command = commands[i];
            Opcode opcode = command.Opcode;
            if (opcode == Opcode.PushLayer)
            {
                LayerParams layer = command.AsPushLayer(subList.Payloads).Parameters;
                exposes = isolated == 0 && layer.Composite != CompositeOperator.SourceOver;
                scopes.Add(layer.Isolated);
                if (layer.Isolated)
                {
                    isolated++;
                }
            }
            else if (ScopeStack.IsOpening(opcode))
            {
                scopes.Add(false);
            }
            else if (ScopeStack.IsClosing(opcode))
            {
                if (scopes.Count > 0)
                {
                    if (scopes[^1])
                    {
                        isolated--;
                    }

                    scopes.RemoveAt(scopes.Count - 1);
                }
            }
            else if (opcode == Opcode.DrawList && isolated == 0)
            {
                exposes = SubListExposesComposite(command.AsDrawList(subList.Payloads).SubList.Index);
            }
        }

        _compositeMemo[id] = exposes ? (byte)2 : (byte)1;
        return exposes;
    }

    // ------------------------------------------------------------------ paints and text

    private void DrawGlyphRun(in DrawGlyphRunView draw, SubListId? scope, int index)
    {
        Add(scope, index, index, BackendCapabilities.TextAsGlyphs);
        if (draw.FillPaint is { } fill)
        {
            CheckPaint(fill, scope, index);
        }

        if (draw.StrokePaint is { } stroke)
        {
            CheckPaint(stroke, scope, index);
        }
    }

    // The capability a paint needs, if the backend lacks it; a pattern paint also makes its tile sub-list reachable.
    private void CheckPaint(PaintId id, SubListId? scope, int index)
    {
        if (!_list.Resources.Paints.TryGet(id, out Paint paint))
        {
            return;
        }

        switch (paint.Kind)
        {
            case PaintKind.RectGradient:
                Add(scope, index, index, BackendCapabilities.RectGradients);
                break;
            case PaintKind.ShapeGradient:
                Add(scope, index, index, BackendCapabilities.ShapeGradients);
                break;
            case PaintKind.SweepGradient:
                Add(scope, index, index, BackendCapabilities.SweepGradients);
                break;
            case PaintKind.Pattern:
                if (paint is PatternPaint { TileSubList: { } tile })
                {
                    MarkReached(tile);
                }
                else if (paint is PatternPaint { TileImage: { } picture })
                {
                    MarkContent(picture);
                }

                Add(scope, index, index, BackendCapabilities.PatternPaint);
                break;
            case PaintKind.Image:
                if (paint is ImagePaint image)
                {
                    MarkContent(image.Image);
                }

                if (paint is ImagePaint { TileMode: not ImageTileMode.None })
                {
                    Add(scope, index, index, BackendCapabilities.ImageTiling);
                }

                break;
            default:
                break;
        }
    }

    // The content of a vector picture is drawn as a sub-list, which the rewriter maps with the picture.
    private void MarkContent(ImageId id)
    {
        if (_list.Resources.Images.TryGet(id, out object image) && image is ImageResource { VectorContent: { } content })
        {
            MarkReached(content);
        }
    }

    private void MarkReached(SubListId id)
    {
        int count = _list.Resources.SubListCount;
        if ((uint)id.Index < (uint)count)
        {
            _reached ??= new byte[count];
            _reached[id.Index] = 1;
        }
    }

    // ------------------------------------------------------------------ scopes and entries

    private void Push(bool isolated, int firstEntry)
    {
        int nearest = NearestIsolatedAncestor();
        EnsureFrame();
        _frames![_depth++] = new Frame
        {
            NearestIsolated = nearest,
            FirstEntry = firstEntry,
            OpenIndex = -1,
            Isolated = isolated,
        };
    }

    private void PushWithEntry(SubListId? scope, int index, BackendCapabilities capability)
    {
        int first = Count;
        Add(scope, index, index, capability);
        Push(false, first);
        _frames![_depth - 1].EntryCount = Count - first;
    }

    private void Pop(int index)
    {
        if (_depth == 0)
        {
            return;
        }

        CloseEntries(_frames![--_depth], index);
    }

    // Gives the entries opened by a scope the index of the command that closes it.
    private readonly void CloseEntries(in Frame frame, int closingIndex)
    {
        for (int slot = frame.FirstEntry; slot < frame.FirstEntry + frame.EntryCount; slot++)
        {
            FallbackEntry entry = _entries![slot];
            _entries[slot] = entry with { EndIndex = closingIndex };
        }
    }

    private readonly int Count => _entries?.Count ?? 0;

    // Records an entry when the backend lacks the capability; returns its slot or -1.
    private int Add(SubListId? scope, int index, int endIndex, BackendCapabilities capability, FallbackRule? rule = null)
    {
        if ((_missing & capability) == 0)
        {
            return -1;
        }

        _entries ??= [];
        _entries.Add(new FallbackEntry(scope, index, endIndex, capability, rule ?? FallbackPlanner.RuleFor(capability)));
        return _entries.Count - 1;
    }

    private void EnsureFrame()
    {
        if (_frames is null)
        {
            _frames = ArrayPool<Frame>.Shared.Rent(16);
        }
        else if (_depth == _frames.Length)
        {
            Frame[] larger = ArrayPool<Frame>.Shared.Rent(_frames.Length * 2);
            Array.Copy(_frames, larger, _depth);
            ArrayPool<Frame>.Shared.Return(_frames);
            _frames = larger;
        }
    }

    private readonly FallbackPlan Finish(BackendCapabilities capabilities)
    {
        if (_entries is null)
        {
            return FallbackPlan.CreateEmpty(_list, capabilities);
        }

        FallbackEntry[] array = [.. _entries];
        Array.Sort(array, FallbackEntry.Compare);
        return new FallbackPlan(_list, capabilities, array);
    }

    // One open scope.
    private struct Frame
    {
        public bool Isolated;
        public bool HasBlend;
        public bool HasComposite;
        public int NearestIsolated;
        public int FirstEntry;
        public int EntryCount;
        public int OpenIndex;
    }
}
