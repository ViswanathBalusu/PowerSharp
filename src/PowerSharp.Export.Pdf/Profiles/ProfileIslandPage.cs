// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Export.Pdf.Profiles;

/// <summary>How the raster islands of a profile are made.</summary>
/// <param name="Dpi">The resolution per inch of the page.</param>
/// <param name="PixelLimit">The most pixels of an island.</param>
/// <param name="InvisibleText">Whether the text of what becomes pixels is written again without paint (FR-PDF-097).</param>
/// <param name="Limits">The limits of the operation, or <see langword="null"/>.</param>
/// <param name="Diagnostics">Receives the diagnostics, or <see langword="null"/>.</param>
internal readonly record struct ProfileIslandSettings(float Dpi, long PixelLimit, bool InvisibleText, ResourceLimits? Limits, DiagnosticsReporter? Diagnostics);

/// <summary>Copies a page command by command, so that some of its commands can be replaced by raster islands (spec 27 FR-PDF-066, section 6.7).</summary>
internal sealed class ProfileIslandPage
{
    private static readonly RectangleF s_unit = new(0f, 0f, 1f, 1f);
    private readonly DisplayList _source;
    private readonly DisplayListBuilder.SubListImporter _importer;
    private readonly ProfileIslandSettings _settings;
    private readonly List<StructureRole> _tags = [];

    /// <summary>Starts the copy of a page.</summary>
    /// <param name="source">The page.</param>
    /// <param name="settings">How islands are made.</param>
    public ProfileIslandPage(DisplayList source, in ProfileIslandSettings settings)
    {
        _source = source;
        _settings = settings;
        Builder = new DisplayListBuilder(source.PageSize, source.Info, source.Background, null, settings.Limits);
        _importer = new DisplayListBuilder.SubListImporter(Builder, source);
        _importer.CopyResources();
    }

    /// <summary>Gets the builder of the copy.</summary>
    public DisplayListBuilder Builder { get; }

    /// <summary>Tells whether an opcode opens a scope.</summary>
    public static bool Opens(Opcode opcode)
    {
        return opcode is Opcode.PushTransform or Opcode.PushClip or Opcode.PushClipGlyphs or Opcode.PushLayer or Opcode.BeginTag or Opcode.BeginArtifact or Opcode.BeginElement;
    }

    /// <summary>Tells whether an opcode closes a scope.</summary>
    public static bool Closes(Opcode opcode)
    {
        return opcode is Opcode.PopTransform or Opcode.PopClip or Opcode.PopLayer or Opcode.EndTag or Opcode.EndArtifact or Opcode.EndElement;
    }

    /// <summary>Finds the command that closes the scope that a command opens.</summary>
    public static int FindEnd(ReadOnlySpan<Command> commands, int opening)
    {
        int depth = 0;
        for (int i = opening; i < commands.Length; i++)
        {
            depth += Opens(commands[i].Opcode) ? 1 : Closes(commands[i].Opcode) ? -1 : 0;
            if (depth == 0)
            {
                return i;
            }
        }

        return commands.Length - 1;
    }

    /// <summary>Copies a page with the commands of its sub-lists in the place of the commands that draw them.</summary>
    public static DisplayList Expand(DisplayList page, in ProfileIslandSettings settings)
    {
        var copy = new ProfileIslandPage(page, settings);
        copy.Inline(page.Commands, page.Payloads);
        return copy.Builder.Build();
    }

    /// <summary>Copies the first commands of the page as a page of its own, for an island that shows the page up to there.</summary>
    /// <param name="count">The number of commands; scopes that are open there are closed.</param>
    public DisplayList CopyStart(int count)
    {
        var copy = new ProfileIslandPage(_source, _settings);
        copy._importer.Replay(copy.Builder, _source.Commands[..count], _source.Payloads);
        copy.Builder.CloseScopesTo(0);
        return copy.Builder.Build();
    }

    /// <summary>Copies one command.</summary>
    public void Copy(int index)
    {
        Command command = _source.Commands[index];
        if (command.Opcode == Opcode.BeginTag)
        {
            _tags.Add(((StructureTag)_source.Resources[command.AsBeginTag().Tag]).Role);
        }
        else if (command.Opcode == Opcode.EndTag)
        {
            _tags.RemoveAt(_tags.Count - 1);
        }

        _importer.Replay(Builder, _source.Commands.Slice(index, 1), _source.Payloads);
    }

    /// <summary>Copies of a range of whole scopes only what is not painted: the structure, the links and, when the settings ask for it, the text.</summary>
    public void CopyWithoutPaint(int first, int last)
    {
        ReadOnlySpan<Command> commands = _source.Commands;
        for (int i = first; i <= last; i++)
        {
            switch (commands[i].Opcode)
            {
                case Opcode.DrawGlyphRun:
                    WriteText(commands[i].AsDrawGlyphRun(_source.Payloads).GlyphRun);
                    break;
                case Opcode.PushClipGlyphs:
                    WriteText(commands[i].AsPushClipGlyphs().GlyphRun);
                    break;
                case Opcode.PushTransform or Opcode.PopTransform or Opcode.BeginTag or Opcode.EndTag or Opcode.BeginArtifact or Opcode.EndArtifact
                    or Opcode.BeginElement or Opcode.EndElement or Opcode.Link:
                    Copy(i);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>
    /// Draws an island in the space of the page. It is content of the figure or the formula that is open, and otherwise an artifact: the
    /// structure has the content that it shows.
    /// </summary>
    /// <param name="request">The island.</param>
    /// <param name="resolution">Its resolution.</param>
    /// <returns>Whether it could be drawn; the current transform may have no inverse.</returns>
    public bool DrawIsland(IslandRequest request, in IslandResolution resolution)
    {
        if (!Matrix3x2.Invert(Builder.CurrentTransform, out Matrix3x2 toLocal))
        {
            return false;
        }

        // An island without capabilities has no text of its own: CopyWithoutPaint has written it.
        ImageId image = Builder.AddImage((object)new IslandImageResource(request, BackendCapabilities.None, resolution.PixelSize, resolution.RequestedDpi));
        RectangleF bounds = request.Bounds;
        Matrix3x2 placement = new Matrix3x2(bounds.Width, 0f, 0f, bounds.Height, bounds.X, bounds.Y) * toLocal;
        bool isArtifact = !(_tags.Count > 0 && _tags[^1] is StructureRole.Figure or StructureRole.Formula);
        if (isArtifact)
        {
            Builder.BeginArtifact(ArtifactKind.Layout);
        }

        Builder.DrawImage(image, placement, s_unit, ImageInterpolation.Bilinear, 1f);
        if (isArtifact)
        {
            Builder.EndArtifact();
        }

        return true;
    }

    private void WriteText(GlyphRunId id)
    {
        if (_settings.InvisibleText && _source.Resources[id] is GlyphRun { GlyphCount: > 0 } run)
        {
            Builder.DrawGlyphRun(Builder.AddGlyphRun(run));
        }
    }

    private void Inline(ReadOnlySpan<Command> commands, CommandPayloads payloads)
    {
        for (int i = 0; i < commands.Length; i++)
        {
            if (commands[i].Opcode != Opcode.DrawList)
            {
                _importer.Replay(Builder, commands.Slice(i, 1), payloads);
                continue;
            }

            DrawListView list = commands[i].AsDrawList(payloads);
            SubList content = _source.Resources.SubLists[list.SubList];
            Builder.PushTransform(list.Transform);
            Inline(content.Commands, content.Payloads);
            Builder.PopTransform();
        }
    }
}
