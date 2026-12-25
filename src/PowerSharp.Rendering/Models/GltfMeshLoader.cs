// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using static PowerSharp.GltfJson;

namespace PowerSharp.Rendering.Models;

/// <summary>Why a model has no meshes to draw.</summary>
internal enum GltfMeshError
{
    /// <summary>There are meshes.</summary>
    None,

    /// <summary>The container or the description of the scene is not valid.</summary>
    Invalid,

    /// <summary>The model needs something that is not read: another file, sparse or compressed data, a skin, or morph targets.</summary>
    Unsupported,

    /// <summary>The model is over a limit of <see cref="GltfMeshLimits"/>.</summary>
    TooLarge,

    /// <summary>The default scene has no triangles.</summary>
    Empty,
}

/// <summary>The most that is read of a model.</summary>
/// <param name="MaxVertices">The most vertices, and the most indices, of all meshes together.</param>
/// <param name="MaxTriangles">The most triangles that the scene draws. A mesh counts as often as nodes show it.</param>
internal sealed record GltfMeshLimits(int MaxVertices = 2_000_000, int MaxTriangles = 2_000_000)
{
    internal static GltfMeshLimits Default { get; } = new();
}

/// <summary>The part of a glTF material that simple shading uses.</summary>
/// <param name="Red">The linear red of the base color.</param>
/// <param name="Green">The linear green of the base color.</param>
/// <param name="Blue">The linear blue of the base color.</param>
/// <param name="IsDoubleSided">Whether the back of a triangle is seen.</param>
/// <param name="IsVisible">Whether anything is seen; a base color can be transparent.</param>
/// <param name="HasTexture">Whether the base color comes from an image, which is not read.</param>
internal sealed record GltfMaterial(double Red, double Green, double Blue, bool IsDoubleSided, bool IsVisible, bool HasTexture)
{
    /// <summary>Gets the material of a primitive that states none.</summary>
    internal static GltfMaterial Default { get; } = new(1, 1, 1, false, true, false);
}

/// <summary>Triangles of a mesh, in the space of the mesh.</summary>
/// <param name="Positions">The positions, three numbers each.</param>
/// <param name="Normals">The normals, three numbers each, or <see langword="null"/> for triangles that are flat.</param>
/// <param name="Indices">The vertices of the triangles, three each.</param>
/// <param name="Material">The material.</param>
internal sealed record GltfPrimitive(float[] Positions, float[]? Normals, int[] Indices, GltfMaterial Material);

/// <summary>A node that shows a mesh.</summary>
/// <param name="Mesh">The primitives of the mesh.</param>
/// <param name="Matrix">The matrix from the space of the mesh to that of the scene, in column-major order.</param>
internal sealed record GltfInstance(IReadOnlyList<GltfPrimitive> Mesh, double[] Matrix);

/// <summary>The triangles of the default scene of a model.</summary>
/// <param name="Instances">The nodes that show meshes.</param>
internal sealed record GltfScene(IReadOnlyList<GltfInstance> Instances)
{
    /// <summary>Gets a value that tells whether a material that is seen needs an image.</summary>
    internal bool HasTextures => Instances.Any(static instance => instance.Mesh.Any(static primitive => primitive.Material is { IsVisible: true, HasTexture: true }));
}

/// <summary>
/// Reads the triangles of the default scene of a binary glTF 2.0 model: positions, normals and indices from the BIN chunk, and the transforms of the nodes (T15.24.01, FR-MED-207; glTF 2.0
/// specification sections 3.5 to 3.7 and 3.9).
/// </summary>
/// <remarks>
/// <para>
/// <b>Untrusted input.</b> The container is checked by <see cref="GlbValidator"/> and the arrays of the description are held to the limits of media. Every accessor is checked against its view, its buffer
/// and the BIN chunk before memory is allocated, and all meshes together have the vertices and triangles of <see cref="GltfMeshLimits"/> at most. What is wrong is a result, never an exception.
/// </para>
/// <para>
/// <b>Whole or not at all.</b> A model with a part that is not read gives no triangles, because a picture without that part would be wrong. Points and lines are left out: a model of only those is empty.
/// </para>
/// </remarks>
internal static class GltfMeshLoader
{
    private const int JsonOffset = 20;
    private const int BufferLength = 64 * 1024;

    /// <summary>Reads the model that starts at the position of a stream and ends at its end.</summary>
    /// <param name="stream">A stream that can seek. It is not disposed.</param>
    /// <param name="error">Why there is no scene.</param>
    /// <param name="limits">The most that is read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The scene, or <see langword="null"/>.</returns>
    internal static GltfScene? Load(Stream stream, out GltfMeshError error, GltfMeshLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        long start = stream.Position;
        GlbValidationResult container = GlbValidator.Validate(stream, cancellationToken: cancellationToken);
        if (!container.IsValid)
        {
            error = container.Error == GlbError.JsonTooLarge ? GltfMeshError.TooLarge : GltfMeshError.Invalid;
            return null;
        }

        try
        {
            byte[] json = new byte[container.JsonLength];
            stream.Position = start + JsonOffset;
            stream.ReadExactly(json);
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = GlbValidator.MaxJsonDepth });
            GltfScene scene = new Reader(document.RootElement, stream, start, container, limits ?? GltfMeshLimits.Default, cancellationToken).Read();
            error = scene.Instances.Count == 0 ? GltfMeshError.Empty : GltfMeshError.None;
            return scene.Instances.Count == 0 ? null : scene;
        }
        catch (GltfException exception)
        {
            error = exception.Error;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or EndOfStreamException)
        {
            // InvalidOperationException: a name that is compared holds escapes that are not Unicode text.
            error = GltfMeshError.Invalid;
        }

        return null;
    }

    private sealed class GltfException(GltfMeshError error) : Exception
    {
        public GltfMeshError Error { get; } = error;
    }

    private enum Component
    {
        SByte = 5120,
        Byte = 5121,
        Short = 5122,
        UShort = 5123,
        UInt = 5125,
        Float = 5126,
    }

    // Where the elements of an accessor are in the stream.
    private readonly record struct Accessor(long Offset, int Count, int Stride, Component Component, int Size, bool IsNormalized);

    private sealed class Reader
    {
        private readonly JsonElement _root;
        private readonly Stream _stream;
        private readonly long _start;
        private readonly GlbValidationResult _container;
        private readonly CancellationToken _cancellation;
        private readonly JsonElement[] _nodes;
        private readonly JsonElement[] _meshes;
        private readonly JsonElement[] _accessors;
        private readonly JsonElement[] _views;
        private readonly JsonElement[] _buffers;
        private readonly JsonElement[] _materials;
        private readonly Dictionary<int, GltfPrimitive[]> _read = [];
        private readonly int _mostTriangles;
        private int _verticesLeft;
        private int _indicesLeft;

        public Reader(JsonElement root, Stream stream, long start, GlbValidationResult container, GltfMeshLimits limits, CancellationToken cancellation)
        {
            _root = root;
            _stream = stream;
            _start = start;
            _container = container;
            _cancellation = cancellation;
            _verticesLeft = _indicesLeft = limits.MaxVertices;
            _mostTriangles = limits.MaxTriangles;
            _nodes = List("nodes");
            _meshes = List("meshes");
            _accessors = List("accessors");
            _views = List("bufferViews");
            _buffers = List("buffers");
            _materials = List("materials");
        }

        public GltfScene Read()
        {
            // Data that a required extension holds is not where this looks for it. How a surface looks does not matter here.
            foreach (JsonElement extension in List("extensionsRequired"))
            {
                string name = extension.ValueKind == JsonValueKind.String ? extension.GetString()! : string.Empty;
                if (name is not ("KHR_mesh_quantization" or "KHR_lights_punctual")
                    && !name.StartsWith("KHR_materials_", StringComparison.Ordinal) && !name.StartsWith("KHR_texture_", StringComparison.Ordinal) && !name.StartsWith("EXT_texture_", StringComparison.Ordinal))
                {
                    throw new GltfException(GltfMeshError.Unsupported);
                }
            }

            JsonElement[] scenes = List("scenes");
            int scene = 0;
            if (scenes.Length == 0 || (_root.TryGetProperty("scene", out _) && !TryGetIndex(_root, "scene", scenes.Length, out scene)))
            {
                throw new GltfException(scenes.Length == 0 ? GltfMeshError.Empty : GltfMeshError.Invalid);
            }

            // The nodes are trees, so a node that is met again is an error of the file and is not followed.
            var instances = new List<GltfInstance>();
            var seen = new HashSet<int>();
            var open = new Stack<(int Node, double[] Parent)>();
            Push(scenes[scene], "nodes", Identity);
            long triangles = 0;
            while (open.TryPop(out (int Node, double[] Parent) next))
            {
                _cancellation.ThrowIfCancellationRequested();
                JsonElement node = _nodes[next.Node];
                double[] matrix = Multiply(next.Parent, LocalMatrix(node));
                if (TryGetIndex(node, "mesh", _meshes.Length, out int mesh))
                {
                    if (node.TryGetProperty("skin", out _) || IsMorphed(node))
                    {
                        throw new GltfException(GltfMeshError.Unsupported);
                    }

                    if (!Array.TrueForAll(matrix, double.IsFinite))
                    {
                        throw new GltfException(GltfMeshError.Invalid);
                    }

                    GltfPrimitive[] primitives = GetMesh(mesh);
                    foreach (GltfPrimitive primitive in primitives)
                    {
                        triangles += primitive.Indices.Length / 3;
                    }

                    if (triangles > _mostTriangles)
                    {
                        throw new GltfException(GltfMeshError.TooLarge);
                    }

                    if (primitives.Length > 0)
                    {
                        instances.Add(new GltfInstance(primitives, matrix));
                    }
                }

                Push(node, "children", matrix);
            }

            return new GltfScene(instances);

            void Push(JsonElement owner, string name, double[] matrix)
            {
                foreach (JsonElement item in Items(owner, name))
                {
                    if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out int index) && index >= 0 && index < _nodes.Length && seen.Add(index))
                    {
                        open.Push((index, matrix));
                    }
                }
            }
        }

        private JsonElement[] List(string name)
        {
            return _root.TryGetProperty(name, out JsonElement items) && items.ValueKind == JsonValueKind.Array && items.GetArrayLength() > Media.MediaLimits.MaxGlbObjects
                ? throw new GltfException(GltfMeshError.TooLarge)
                : Items(_root, name);
        }

        private static bool IsMorphed(JsonElement owner)
        {
            return Items(owner, "weights").Any(static weight => weight.ValueKind != JsonValueKind.Number || !weight.TryGetDouble(out double value) || value != 0);
        }

        // A mesh is read once, however many nodes show it.
        private GltfPrimitive[] GetMesh(int index)
        {
            if (!_read.TryGetValue(index, out GltfPrimitive[]? primitives))
            {
                JsonElement mesh = _meshes[index];
                if (IsMorphed(mesh))
                {
                    throw new GltfException(GltfMeshError.Unsupported);
                }

                _read[index] = primitives = [.. Items(mesh, "primitives").Select(ReadPrimitive).OfType<GltfPrimitive>()];
            }

            return primitives;
        }

        private GltfPrimitive? ReadPrimitive(JsonElement primitive)
        {
            _cancellation.ThrowIfCancellationRequested();
            if (primitive.ValueKind != JsonValueKind.Object || !primitive.TryGetProperty("attributes", out JsonElement attributes))
            {
                throw new GltfException(GltfMeshError.Invalid);
            }

            // Triangles, a strip of them or a fan.
            int mode = 4;
            if (primitive.TryGetProperty("mode", out _) && !TryGetIndex(primitive, "mode", 7, out mode))
            {
                throw new GltfException(GltfMeshError.Invalid);
            }

            if (mode < 4 || !TryGetIndex(attributes, "POSITION", _accessors.Length, out int position))
            {
                return null;
            }

            Accessor positions = GetAccessor(position, "VEC3");
            int[] indices = ReadTriangles(primitive, mode, positions.Count);
            if (indices.Length == 0)
            {
                return null;
            }

            Take(ref _verticesLeft, positions.Count);
            float[] places = ReadVectors(positions);
            float[]? normals = null;
            if (attributes.TryGetProperty("NORMAL", out _))
            {
                Accessor directions = TryGetIndex(attributes, "NORMAL", _accessors.Length, out int normal) ? GetAccessor(normal, "VEC3") : throw new GltfException(GltfMeshError.Invalid);
                normals = directions.Count == positions.Count ? ReadVectors(directions) : throw new GltfException(GltfMeshError.Invalid);
            }

            return new GltfPrimitive(places, normals, indices, ReadMaterial(primitive));
        }

        private int[] ReadTriangles(JsonElement primitive, int mode, int vertices)
        {
            int[] order;
            if (primitive.TryGetProperty("indices", out _))
            {
                Accessor accessor = TryGetIndex(primitive, "indices", _accessors.Length, out int index) ? GetAccessor(index, "SCALAR") : throw new GltfException(GltfMeshError.Invalid);
                Take(ref _indicesLeft, accessor.Count);
                order = ReadIndices(accessor, vertices);
            }
            else
            {
                Take(ref _indicesLeft, vertices);
                order = [.. Enumerable.Range(0, vertices)];
            }

            if (mode == 4)
            {
                return order.Length % 3 == 0 ? order : order[..^(order.Length % 3)];
            }

            // glTF 2.0 section 3.7.2.1: the triangles of strips and fans, all with the same direction of rotation.
            int count = Math.Max(0, order.Length - 2);
            Take(ref _indicesLeft, 2L * count);
            int[] triangles = new int[3 * count];
            for (int i = 0; i < count; i++)
            {
                (triangles[3 * i], triangles[(3 * i) + 1], triangles[(3 * i) + 2]) = mode == 5
                    ? (order[i], order[i + 1 + (i % 2)], order[i + 2 - (i % 2)])
                    : (order[i + 1], order[i + 2], order[0]);
            }

            return triangles;
        }

        private static void Take(ref int left, long count)
        {
            if (count > left)
            {
                throw new GltfException(GltfMeshError.TooLarge);
            }

            left -= (int)count;
        }

        private GltfMaterial ReadMaterial(JsonElement primitive)
        {
            if (!TryGetIndex(primitive, "material", _materials.Length, out int index))
            {
                return GltfMaterial.Default;
            }

            JsonElement material = _materials[index];
            Span<double> color = [1, 1, 1, 1];
            bool hasTexture = false;
            if (material.ValueKind == JsonValueKind.Object && material.TryGetProperty("pbrMetallicRoughness", out JsonElement surface) && surface.ValueKind == JsonValueKind.Object)
            {
                if (!TryGetNumbers(surface, "baseColorFactor", color))
                {
                    color.Fill(1);
                }

                hasTexture = surface.TryGetProperty("baseColorTexture", out _);
            }

            string mode = TryGetText(material, "alphaMode");
            double cutoff = material.TryGetProperty("alphaCutoff", out JsonElement edge) && edge.ValueKind == JsonValueKind.Number && edge.TryGetDouble(out double value) ? value : 0.5;
            bool isVisible = mode switch
            {
                "MASK" => color[3] >= cutoff,
                "BLEND" => color[3] > 0,
                _ => true,
            };
            return new GltfMaterial(
                Math.Clamp(color[0], 0, 1), Math.Clamp(color[1], 0, 1), Math.Clamp(color[2], 0, 1),
                material.TryGetProperty("doubleSided", out JsonElement both) && both.ValueKind == JsonValueKind.True, isVisible, hasTexture);
        }

        private static string TryGetText(JsonElement owner, string name)
        {
            return owner.ValueKind != JsonValueKind.Object ? throw new GltfException(GltfMeshError.Invalid)
                : owner.TryGetProperty(name, out JsonElement text) && text.ValueKind == JsonValueKind.String ? text.GetString()! : string.Empty;
        }

        private Accessor GetAccessor(int index, string type)
        {
            JsonElement accessor = _accessors[index];
            string stated = TryGetText(accessor, "type");
            if (accessor.TryGetProperty("sparse", out _) || !accessor.TryGetProperty("bufferView", out _))
            {
                throw new GltfException(GltfMeshError.Unsupported);
            }

            long component = GetNumber(accessor, "componentType", 0);
            long count = GetNumber(accessor, "count", 0);
            int bytes = (Component)component switch
            {
                Component.SByte or Component.Byte => 1,
                Component.Short or Component.UShort => 2,
                Component.UInt or Component.Float => 4,
                _ => 0,
            };
            if (stated != type || bytes == 0 || count == 0 || !TryGetIndex(accessor, "bufferView", _views.Length, out int viewIndex))
            {
                throw new GltfException(GltfMeshError.Invalid);
            }

            JsonElement view = _views[viewIndex];
            if (!TryGetIndex(view, "buffer", _buffers.Length, out int bufferIndex))
            {
                throw new GltfException(GltfMeshError.Invalid);
            }

            // Only the first buffer is the BIN chunk; the others are in other files or in the text.
            JsonElement buffer = _buffers[bufferIndex];
            if (buffer.ValueKind != JsonValueKind.Object || bufferIndex != 0 || buffer.TryGetProperty("uri", out _) || _container.BinaryOffset < 0)
            {
                throw new GltfException(GltfMeshError.Unsupported);
            }

            int size = bytes * (type == "SCALAR" ? 1 : 3);
            long stride = GetNumber(view, "byteStride", size);
            long inView = GetNumber(accessor, "byteOffset", 0);
            long offset = GetNumber(view, "byteOffset", 0);
            long length = GetNumber(view, "byteLength", 0);

            // All numbers are below 2^32, so nothing here overflows.
            if (stride < size || stride > 252 || inView + ((count - 1) * stride) + size > length || offset + length > Math.Min(GetNumber(buffer, "byteLength", 0), _container.BinaryLength))
            {
                throw new GltfException(GltfMeshError.Invalid);
            }

            return count > int.MaxValue ? throw new GltfException(GltfMeshError.TooLarge)
                : new Accessor(_start + _container.BinaryOffset + offset + inView, (int)count, (int)stride, (Component)component, size, accessor.TryGetProperty("normalized", out JsonElement normalized) && normalized.ValueKind == JsonValueKind.True);
        }

        private static long GetNumber(JsonElement owner, string name, long missing)
        {
            return owner.ValueKind != JsonValueKind.Object ? throw new GltfException(GltfMeshError.Invalid)
                : !owner.TryGetProperty(name, out JsonElement value) ? missing
                : value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number) && number is >= 0 and <= uint.MaxValue ? number
                : throw new GltfException(GltfMeshError.Invalid);
        }

        private int[] ReadIndices(Accessor accessor, int vertices)
        {
            if (accessor.Component is not (Component.Byte or Component.UShort or Component.UInt))
            {
                throw new GltfException(GltfMeshError.Invalid);
            }

            int[] indices = new int[accessor.Count];
            ForEach(accessor, (index, element) =>
            {
                uint value = accessor.Component switch
                {
                    Component.Byte => element[0],
                    Component.UShort => BinaryPrimitives.ReadUInt16LittleEndian(element),
                    _ => BinaryPrimitives.ReadUInt32LittleEndian(element),
                };
                indices[index] = value < (uint)vertices ? (int)value : throw new GltfException(GltfMeshError.Invalid);
            });
            return indices;
        }

        private float[] ReadVectors(Accessor accessor)
        {
            int bytes = accessor.Size / 3;
            float[] numbers = new float[3 * accessor.Count];
            ForEach(accessor, (index, element) =>
            {
                for (int i = 0; i < 3; i++)
                {
                    float value = ReadNumber(element[(i * bytes)..], accessor);
                    numbers[(3 * index) + i] = float.IsFinite(value) ? value : throw new GltfException(GltfMeshError.Invalid);
                }
            });
            return numbers;
        }

        // glTF 2.0 section 3.6.2.2: a normalized number is a fraction of the largest one.
        private static float ReadNumber(ReadOnlySpan<byte> bytes, in Accessor accessor)
        {
            (float value, float most) = accessor.Component switch
            {
                Component.SByte => ((sbyte)bytes[0], sbyte.MaxValue),
                Component.Byte => (bytes[0], byte.MaxValue),
                Component.Short => (BinaryPrimitives.ReadInt16LittleEndian(bytes), short.MaxValue),
                Component.UShort => (BinaryPrimitives.ReadUInt16LittleEndian(bytes), (float)ushort.MaxValue),
                Component.Float => (BinaryPrimitives.ReadSingleLittleEndian(bytes), 1f),
                _ => throw new GltfException(GltfMeshError.Invalid),
            };
            return accessor.IsNormalized && accessor.Component != Component.Float ? Math.Max(value / most, -1) : value;
        }

        private delegate void ElementReader(int index, ReadOnlySpan<byte> element);

        private void ForEach(in Accessor accessor, ElementReader read)
        {
            // Whole elements with their gaps; the last element has no gap.
            byte[] buffer = new byte[(int)Math.Min(BufferLength / accessor.Stride * accessor.Stride, (long)accessor.Count * accessor.Stride)];
            int perBuffer = buffer.Length / accessor.Stride;
            _stream.Position = accessor.Offset;
            for (int done = 0; done < accessor.Count;)
            {
                _cancellation.ThrowIfCancellationRequested();
                int count = Math.Min(perBuffer, accessor.Count - done);
                int length = done + count == accessor.Count ? ((count - 1) * accessor.Stride) + accessor.Size : count * accessor.Stride;
                _stream.ReadExactly(buffer, 0, length);
                for (int i = 0; i < count; i++)
                {
                    read(done + i, buffer.AsSpan(i * accessor.Stride, accessor.Size));
                }

                done += count;
            }
        }
    }
}
