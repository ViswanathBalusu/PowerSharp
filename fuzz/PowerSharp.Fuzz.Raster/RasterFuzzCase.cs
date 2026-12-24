// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Execution;

namespace PowerSharp.Fuzz.Raster;

/// <summary>What one input of the raster fuzz target drew.</summary>
/// <param name="Label">The kind of the input.</param>
/// <param name="Pixels">The premultiplied pixels, row by row; empty for an invalid list.</param>
/// <param name="Commands">The number of commands of the page.</param>
internal sealed record RasterFuzzOutcome(string Label, byte[] Pixels, int Commands);

/// <summary>
/// The work of the raster fuzz target (T25.15.03, TR-RAS-012), apart from the fuzzer so that the unit tests run it too. An input is a record of <see cref="Length"/> bytes; what is missing of it is
/// zero: the kind (a generated list, an invalid one, a conformance scene), the seed or the number of the scene, the size of the picture, and how the list is placed in it.
/// </summary>
internal static class RasterFuzzCase
{
    /// <summary>The bytes of an input that are read.</summary>
    internal const int Length = 20;

    // A larger picture only takes time, unless it is above the limit.
    private const long MostPixels = 1 << 20;

    private const string SceneSuffix = ".dl.txt";

    private static readonly Lazy<string[]> s_scenes = new(static () =>
        [.. typeof(RasterFuzzCase).Assembly.GetManifestResourceNames().Where(static name => name.EndsWith(SceneSuffix, StringComparison.Ordinal)).Order(StringComparer.Ordinal)]);

    /// <summary>Gets the names of the conformance scenes that inputs can draw.</summary>
    internal static IReadOnlyList<string> Scenes => s_scenes.Value;

    /// <summary>Creates an input.</summary>
    /// <param name="kind">0 for a generated list, 1 for an invalid one, 2 for a scene.</param>
    /// <param name="seed">The seed, or the number of the scene.</param>
    /// <param name="width">The width of the picture less 1.</param>
    /// <param name="height">The height of the picture less 1.</param>
    /// <param name="placement">The flags of the placement.</param>
    internal static byte[] Input(byte kind, int seed, ushort width, ushort height, byte placement = 0)
    {
        byte[] input = new byte[Length];
        input[0] = kind;
        BinaryPrimitives.WriteInt32LittleEndian(input.AsSpan(1), seed);
        BinaryPrimitives.WriteUInt16LittleEndian(input.AsSpan(5), width);
        BinaryPrimitives.WriteUInt16LittleEndian(input.AsSpan(7), height);
        input[9] = placement;
        return input;
    }

    /// <summary>Draws an input.</summary>
    /// <param name="input">The input.</param>
    /// <param name="scope">The operation, whose limits and memory budget hold for the render.</param>
    /// <returns>What was drawn.</returns>
    /// <exception cref="InvalidOperationException">The validator took an invalid list, or the render did not give its memory back.</exception>
    internal static RasterFuzzOutcome Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        Span<byte> record = stackalloc byte[Length];
        record.Clear();
        input[..Math.Min(input.Length, Length)].CopyTo(record);
        int kind = record[0] % 3;
        int seed = BinaryPrimitives.ReadInt32LittleEndian(record[1..]);
        if (kind == 1)
        {
            return Reject(seed & int.MaxValue);
        }

        // The sides reach over the limit of a side, and their product over that of the pixels.
        int width = 1 + BinaryPrimitives.ReadUInt16LittleEndian(record[5..]);
        int height = 1 + BinaryPrimitives.ReadUInt16LittleEndian(record[7..]);
        long pixels = (long)width * height;
        if (pixels > MostPixels && pixels <= scope.Limits.MaxRenderPixels)
        {
            height = (int)Math.Max(1, MostPixels / width);
        }

        using var blobs = new BlobStore();
        DisplayList source;
        Matrix3x2 place;
        if (kind == 2)
        {
            source = ReadScene(Scenes[(int)((uint)seed % (uint)Scenes.Count)], blobs);
            place = Matrix3x2.CreateScale(width / source.PageSize.Width, height / source.PageSize.Height);
        }
        else
        {
            GeneratedScene generated = RandomDisplayListGenerator.Generate(seed);
            source = generated.Page;
            place = generated.DeviceTransform;
        }

        DisplayList page = Place(source, place, new SizeF(width, height), record[9..]);
        var backend = new ManagedRasterBackend(new RasterBackendOptions
        {
            Limits = RasterLimits.From(scope.Limits),
            Budget = scope.Budget,
            ImageMaterializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs }),
        });
        long before = scope.Budget.GetCharged(LimitIds.MemoryBudgetBytes);
        byte[] drawn;
        using (RasterImage image = backend.Rasterize(page, new PixelSize(width, height), scope.Cancellation))
        {
            drawn = new byte[checked(width * height * 4)];
            for (int y = 0; y < height; y++)
            {
                image.GetRowSpan(y)[..(width * 4)].CopyTo(drawn.AsSpan(y * width * 4));
            }
        }

        long kept = scope.Budget.GetCharged(LimitIds.MemoryBudgetBytes) - before;
        return kept == 0
            ? new RasterFuzzOutcome(kind == 2 ? "scene" : "generated", drawn, page.CommandCount)
            : throw new InvalidOperationException(FormattableString.Invariant($"The render kept {kept} bytes of the memory budget."));
    }

    private static RasterFuzzOutcome Reject(int seed)
    {
        InvalidScene invalid = RandomDisplayListGenerator.GenerateInvalid(seed);
        try
        {
            DisplayListValidator.Validate(invalid.Commands, invalid.Payloads, invalid.Resources);
        }
        catch (ArgumentException)
        {
            return new RasterFuzzOutcome("invalid-" + invalid.Kind, [], invalid.Commands.Length);
        }

        throw new InvalidOperationException(FormattableString.Invariant($"The validator took an invalid list of the kind {invalid.Kind}."));
    }

    // Draws the list as a part of another one, turned, sheared, moved, in a layer or twice, as the input says.
    private static DisplayList Place(DisplayList source, Matrix3x2 place, SizeF size, ReadOnlySpan<byte> choices)
    {
        var builder = new DisplayListBuilder(size);
        SubListId list = builder.ImportSubList(source);
        byte flags = choices[0];
        if ((flags & 1) != 0)
        {
            place *= Matrix3x2.CreateRotation(choices[1] / 255f * MathF.Tau, new Vector2(size.Width / 2, size.Height / 2));
        }

        if ((flags & 2) != 0)
        {
            place *= new Matrix3x2(Small(choices[2]), Small(choices[3]), Small(choices[4]), Small(choices[5]), 0, 0);
        }

        if ((flags & 4) != 0)
        {
            place *= Matrix3x2.CreateTranslation(MathF.ScaleB((sbyte)choices[6], choices[7] % 20), MathF.ScaleB((sbyte)choices[8], choices[7] / 13));
        }

        bool isLayer = (flags & 8) != 0;
        if (isLayer)
        {
            BlendMode[] modes = Enum.GetValues<BlendMode>();
            builder.PushLayer(new LayerParams(choices[9] / 255f, modes[choices[10] % modes.Length]));
        }

        builder.DrawList(list, place);
        if ((flags & 16) != 0)
        {
            builder.DrawList(list, place * Matrix3x2.CreateScale(-1, 1));
        }

        if (isLayer)
        {
            builder.PopLayer();
        }

        return builder.Build();

        static float Small(byte value)
        {
            return (sbyte)value / 32f;
        }
    }

    private static DisplayList ReadScene(string name, BlobStore blobs)
    {
        return DisplayListTextReader.Read(Encoding.UTF8.GetString(ReadResource(name)), new BoxGlyphs(), asset => AddAsset(asset, blobs));
    }

    private static BlobId AddAsset(string name, BlobStore blobs)
    {
        return blobs.Add(ReadResource(typeof(RasterFuzzCase).Assembly.GetManifestResourceNames().First(resource => resource.StartsWith("assets/" + name + ".", StringComparison.Ordinal))));
    }

    private static byte[] ReadResource(string name)
    {
        using Stream stream = typeof(RasterFuzzCase).Assembly.GetManifestResourceStream(name)!;
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private sealed class BoxGlyphs : IFontFaceResolver
    {
        public IFontFaceRef? Resolve(FontFaceIdentity identity)
        {
            return new BoxGlyphFontFace(identity.Family, identity.Weight, identity.Style, identity.FaceIndex);
        }
    }
}
