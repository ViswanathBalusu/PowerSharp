// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Rendering.Models;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Models;

/// <summary>The triangles of binary glTF models (T15.24.01). The models are written here.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-207")]
public sealed class GltfMeshLoaderTests
{
    private static readonly double[] s_places = [10, 12];
    private static readonly int[] s_order = [0, 1, 2, 0, 2, 3];
    private static readonly float[] s_square = [0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 1, 0];

    private static GltfScene Load(byte[] model)
    {
        GltfScene? scene = GltfMeshLoader.Load(new MemoryStream(model), out GltfMeshError error);
        Assert.AreEqual(GltfMeshError.None, error);
        return scene!;
    }

    private static void AssertFails(GltfMeshError expected, byte[] model, GltfMeshLimits? limits = null)
    {
        Assert.IsNull(GltfMeshLoader.Load(new MemoryStream(model), out GltfMeshError error, limits));
        Assert.AreEqual(expected, error);
    }

    private static string Order(GltfScene scene)
    {
        return string.Join(' ', scene.Instances.Single().Mesh.Single().Indices.Chunk(3).Select(static triangle => string.Join(',', triangle)));
    }

    [TestMethod]
    public void Triangles_ComeWithTheMatrixOfTheirNode()
    {
        GltfScene scene = Load(GlbBuilder.Mesh(s_square, [0, 1, 2, 0, 2, 3], "{\"translation\":[10,20,30],\"scale\":[2,2,2],\"children\":[1,2]},{\"mesh\":0},{\"mesh\":0,\"translation\":[1,0,0]}"));

        Assert.HasCount(2, scene.Instances);
        Assert.AreSame(scene.Instances[0].Mesh, scene.Instances[1].Mesh);
        CollectionAssert.AreEquivalent(s_places, scene.Instances.Select(static instance => instance.Matrix[12]).ToArray());
        GltfPrimitive primitive = scene.Instances[0].Mesh.Single();
        CollectionAssert.AreEqual(s_square, primitive.Positions);
        CollectionAssert.AreEqual(s_order, primitive.Indices);
        Assert.IsNull(primitive.Normals);
    }

    [TestMethod]
    [DataRow("", "0,1,2 1,2,3")]
    [DataRow(",\"mode\":4", "0,1,2 1,2,3")]
    [DataRow(",\"mode\":5", "0,1,2 1,1,2 2,1,2 1,3,2")]
    [DataRow(",\"mode\":6", "1,2,0 2,1,0 1,2,0 2,3,0")]
    public void Strips_AndFans_AreTriangles(string mode, string expected)
    {
        Assert.AreEqual(expected, Order(Load(GlbBuilder.Mesh(s_square, [0, 1, 2, 1, 2, 3], primitive: mode))));
    }

    [TestMethod]
    public void WithoutIndices_TheVerticesAreInOrder()
    {
        Assert.AreEqual("0,1,2", Order(Load(GlbBuilder.Mesh(s_square, []))));
    }

    // Shorts that are fractions of the largest one, with a gap after each vertex, and normals of bytes.
    [TestMethod]
    public void QuantizedVectors_AreScaled()
    {
        const string Json = "{\"asset\":{\"version\":\"2.0\"},\"extensionsRequired\":[\"KHR_mesh_quantization\"],\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0}],\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0,\"NORMAL\":1}}]}],"
            + "\"accessors\":[{\"bufferView\":0,\"componentType\":5122,\"normalized\":true,\"count\":3,\"type\":\"VEC3\"},{\"bufferView\":1,\"componentType\":5120,\"normalized\":true,\"count\":3,\"type\":\"VEC3\"}],"
            + "\"bufferViews\":[{\"buffer\":0,\"byteLength\":24,\"byteStride\":8},{\"buffer\":0,\"byteOffset\":24,\"byteLength\":12,\"byteStride\":4}],\"buffers\":[{\"byteLength\":36}]}";
        short[] places = [0, 0, 0, 99, short.MaxValue, 0, 0, 99, 0, short.MinValue, 0, 99];
        byte[] binary = [.. places.SelectMany(System.BitConverter.GetBytes), 0, 0, 127, 0, 0, 0, 127, 0, 0, 0, 129, 0];

        GltfPrimitive primitive = Load(GlbBuilder.Container(Json, binary)).Instances[0].Mesh[0];

        CollectionAssert.AreEqual(new float[] { 0, 0, 0, 1, 0, 0, 0, -1, 0 }, primitive.Positions);
        CollectionAssert.AreEqual(new float[] { 0, 0, 1, 0, 0, 1, 0, 0, -1 }, primitive.Normals);
    }

    [TestMethod]
    public void Materials_GiveTheBaseColor()
    {
        GltfMaterial material = Load(GlbBuilder.Mesh(
            s_square, [0, 1, 2], material: "\"doubleSided\":true,\"alphaMode\":\"MASK\",\"pbrMetallicRoughness\":{\"baseColorFactor\":[0.1,0.2,9,0.4],\"baseColorTexture\":{\"index\":0}}")).Instances[0].Mesh[0].Material;

        Assert.AreEqual(new GltfMaterial(0.1, 0.2, 1, IsDoubleSided: true, IsVisible: false, HasTexture: true), material);
    }

    [TestMethod]
    [DataRow("{\"mesh\":0,\"skin\":0}", "", "", "")]
    [DataRow("{\"mesh\":0,\"weights\":[0,1]}", "", "", "")]
    [DataRow("{\"mesh\":0}", ",\"extensionsRequired\":[\"KHR_draco_mesh_compression\"]", "", "")]
    [DataRow("{\"mesh\":0}", "", ",\"sparse\":{}", "")]
    public void WhatIsNotRead_IsSaid(string node, string more, string accessor, string primitive)
    {
        AssertFails(GltfMeshError.Unsupported, GlbBuilder.Mesh(s_square, [0, 1, 2], node, more: more, accessor: accessor, primitive: primitive));
    }

    [TestMethod]
    [DataRow(",\"byteOffset\":4", "")]
    [DataRow(",\"byteOffset\":-1", "")]
    [DataRow(",\"byteOffset\":4294967296", "")]
    [DataRow("", ",\"mode\":7")]
    public void NumbersThatPointOutOfTheData_AreInvalid(string accessor, string primitive)
    {
        AssertFails(GltfMeshError.Invalid, GlbBuilder.Mesh(s_square, [0, 1, 2], accessor: accessor, primitive: primitive));
    }

    [TestMethod]
    public void AnIndexWithoutAVertex_AndANumberThatIsNotFinite_AreInvalid()
    {
        AssertFails(GltfMeshError.Invalid, GlbBuilder.Mesh(s_square, [0, 1, 4]));
        byte[] model = GlbBuilder.Mesh(s_square, [0, 1, 2]);
        AssertFails(GltfMeshError.Invalid, GlbBuilder.Patch(model, model.Length - 8 - 48, 0x7FC00000));
        AssertFails(GltfMeshError.Invalid, "glTF and no more"u8.ToArray());
    }

    [TestMethod]
    public void Limits_HoldForVerticesIndicesAndTriangles()
    {
        AssertFails(GltfMeshError.TooLarge, GlbBuilder.Mesh(s_square, [0, 1, 2]), new GltfMeshLimits(MaxVertices: 3));
        AssertFails(GltfMeshError.TooLarge, GlbBuilder.Mesh(s_square, [0, 1, 2, 0, 1, 2]), new GltfMeshLimits(MaxVertices: 5));

        // Three nodes show the one triangle.
        const string Nodes = "{\"children\":[1,2,3]},{\"mesh\":0},{\"mesh\":0},{\"mesh\":0}";
        AssertFails(GltfMeshError.TooLarge, GlbBuilder.Mesh(s_square, [0, 1, 2], Nodes), new GltfMeshLimits(MaxTriangles: 2));
        Assert.IsNotNull(GltfMeshLoader.Load(new MemoryStream(GlbBuilder.Mesh(s_square, [0, 1, 2], Nodes)), out _, new GltfMeshLimits(MaxTriangles: 3)));
    }

    [TestMethod]
    public void LinesAndNothing_AreEmpty()
    {
        AssertFails(GltfMeshError.Empty, GlbBuilder.Mesh(s_square, [0, 1, 2], primitive: ",\"mode\":1"));
        AssertFails(GltfMeshError.Empty, GlbBuilder.Mesh(s_square, [0, 1, 2], "{}"));
    }
}
