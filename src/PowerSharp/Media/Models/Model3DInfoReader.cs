// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.Objects;
using static PowerSharp.GltfJson;

namespace PowerSharp;

/// <summary>
/// Reads <see cref="Model3DInfo"/> from the JSON chunk of a binary glTF 2.0 model (spec 15 section 6.12, FR-MED-202). The BIN chunk is not read: the bounds are the <c>min</c> and <c>max</c> that the
/// <c>POSITION</c> accessors must state, transformed by the nodes of the default scene. Skins, morph targets and animations do not change them.
/// </summary>
internal static class Model3DInfoReader
{
    /// <summary>The largest JSON chunk (<c>MaxGlbJsonBytes</c> of spec 15 section 8).</summary>
    internal const int MaxJsonBytes = global::PowerSharp.Media.MediaLimits.MaxGlbJsonBytes;

    /// <summary>The most items of one top-level array (<c>MaxGlbObjects</c> of spec 15 section 8). As many boxes are combined at most.</summary>
    internal const int MaxObjects = global::PowerSharp.Media.MediaLimits.MaxGlbObjects;

    private const int JsonOffset = 20;

    /// <summary>Reads the information of the model that starts at the position of a stream and ends at its end.</summary>
    /// <param name="stream">A stream that can seek. It is not disposed.</param>
    /// <param name="validation">What the validation of the container found.</param>
    /// <param name="maxObjects">The most items of one array.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The information; empty for a model that is not valid or over a limit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot seek.</exception>
    internal static Model3DInfo Read(Stream stream, out GlbValidationResult validation, int maxObjects = MaxObjects, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanSeek)
        {
            throw new ArgumentException("The stream of a 3D model must be able to seek.", nameof(stream));
        }

        long start = stream.Position;
        validation = GlbValidator.Validate(stream, MaxJsonBytes, cancellationToken);
        if (!validation.IsValid)
        {
            return Model3DInfo.Empty;
        }

        // The validator has checked the length against the limit and the end of the data.
        byte[] json = new byte[validation.JsonLength];
        stream.Position = start + JsonOffset;
        stream.ReadExactly(json);
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = GlbValidator.MaxJsonDepth });
        JsonElement root = document.RootElement;
        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Array && property.Value.GetArrayLength() > maxObjects)
            {
                return Model3DInfo.Empty;
            }
        }

        string? generator = root.TryGetProperty("asset", out JsonElement asset) && asset.ValueKind == JsonValueKind.Object
            && asset.TryGetProperty("generator", out JsonElement name) && name.ValueKind == JsonValueKind.String
            ? GetText(name)
            : null;
        return new Model3DInfo(
            generator,
            Items(root, "meshes").Length,
            Items(root, "nodes").Length,
            Items(root, "materials").Length,
            Items(root, "animations").Length,
            Items(root, "images").Length,
            Texts(root, "extensionsUsed"),
            Texts(root, "extensionsRequired"),
            new BoundsWalk(root, maxObjects, cancellationToken).Run());
    }

    private static string[] Texts(JsonElement root, string name)
    {
        return [.. Items(root, name).Where(static item => item.ValueKind == JsonValueKind.String).Select(GetText).OfType<string>()];
    }

    // An escaped half of a surrogate pair is valid JSON but no text.
    private static string? GetText(JsonElement item)
    {
        try
        {
            return item.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private sealed class BoundsWalk
    {
        private readonly JsonElement _root;
        private readonly JsonElement[] _nodes;
        private readonly JsonElement[] _meshes;
        private readonly JsonElement[] _accessors;
        private readonly CancellationToken _cancellation;
        private readonly double[] _min = [double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity];
        private readonly double[] _max = [double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity];
        private int _boxesLeft;

        public BoundsWalk(JsonElement root, int maxBoxes, CancellationToken cancellation)
        {
            _root = root;
            _nodes = Items(root, "nodes");
            _meshes = Items(root, "meshes");
            _accessors = Items(root, "accessors");
            _boxesLeft = maxBoxes;
            _cancellation = cancellation;
        }

        public Box3D? Run()
        {
            JsonElement[] scenes = Items(_root, "scenes");
            int scene = 0;
            if (scenes.Length == 0 || (_root.TryGetProperty("scene", out _) && !TryGetIndex(_root, "scene", scenes.Length, out scene)))
            {
                return null;
            }

            // The nodes are trees, so a node that is met again is an error of the file and is not followed.
            var seen = new HashSet<int>();
            var open = new Stack<(int Node, double[] Parent)>();
            Push(scenes[scene], "nodes", Identity);
            while (open.TryPop(out (int Node, double[] Parent) next))
            {
                _cancellation.ThrowIfCancellationRequested();
                JsonElement node = _nodes[next.Node];
                double[] matrix = Multiply(next.Parent, LocalMatrix(node));
                if (TryGetIndex(node, "mesh", _meshes.Length, out int mesh) && !AddMesh(_meshes[mesh], matrix))
                {
                    return null;
                }

                Push(node, "children", matrix);
            }

            return Array.TrueForAll(_min, double.IsFinite) && Array.TrueForAll(_max, double.IsFinite) ? new Box3D(_min[0], _min[1], _min[2], _max[0], _max[1], _max[2]) : null;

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

        // False when more boxes are combined than the limit, as when many nodes show one large mesh.
        private bool AddMesh(JsonElement mesh, double[] matrix)
        {
            Span<double> low = stackalloc double[3];
            Span<double> high = stackalloc double[3];
            foreach (JsonElement primitive in Items(mesh, "primitives"))
            {
                if (--_boxesLeft < 0)
                {
                    return false;
                }

                if (primitive.ValueKind != JsonValueKind.Object
                    || !primitive.TryGetProperty("attributes", out JsonElement attributes)
                    || !TryGetIndex(attributes, "POSITION", _accessors.Length, out int accessor)
                    || !TryGetNumbers(_accessors[accessor], "min", low)
                    || !TryGetNumbers(_accessors[accessor], "max", high))
                {
                    continue;
                }

                for (int corner = 0; corner < 8; corner++)
                {
                    double x = (corner & 1) == 0 ? low[0] : high[0];
                    double y = (corner & 2) == 0 ? low[1] : high[1];
                    double z = (corner & 4) == 0 ? low[2] : high[2];
                    for (int row = 0; row < 3; row++)
                    {
                        double value = (matrix[row] * x) + (matrix[4 + row] * y) + (matrix[8 + row] * z) + matrix[12 + row];
                        _min[row] = Math.Min(_min[row], value);
                        _max[row] = Math.Max(_max[row], value);
                    }
                }
            }

            return true;
        }
    }
}
