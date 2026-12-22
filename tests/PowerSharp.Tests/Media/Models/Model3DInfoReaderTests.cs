// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Objects;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Media.Models;

/// <summary>The scene facts of models (T15.13.02). The models are written here; the expected boxes are worked out by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-202")]
public sealed class Model3DInfoReaderTests
{
    private const string Asset = "\"asset\":{\"version\":\"2.0\",\"generator\":\"PowerSharp tests\"}";

    // One mesh whose positions go from (0,0,0) to (1,2,3).
    private const string Mesh = "\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0}}]}],\"accessors\":[{\"min\":[0,0,0],\"max\":[1,2,3]}]";

    private static byte[] Glb(string json)
    {
        byte[] text = Encoding.UTF8.GetBytes(json);
        int length = (text.Length + 3) / 4 * 4;
        byte[] data = new byte[20 + length];
        "glTF"u8.CopyTo(data);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), 2);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), data.Length);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(12), length);
        "JSON"u8.CopyTo(data.AsSpan(16));
        text.CopyTo(data, 20);
        data.AsSpan(20 + text.Length).Fill(0x20);
        return data;
    }

    private static Model3DInfo Read(string content, int maxObjects = Model3DInfoReader.MaxObjects)
    {
        Model3DInfo info = Model3DInfoReader.Read(new MemoryStream(Glb("{" + Asset + "," + content + "}")), out GlbValidationResult validation, maxObjects: maxObjects);
        Assert.IsTrue(validation.IsValid, validation.Reason);
        return info;
    }

    [TestMethod]
    public void Facts_ComeFromTheTopLevelArrays()
    {
        Model3DInfo info = Read(
            "\"meshes\":[{},{}],\"nodes\":[{},{},{}],\"materials\":[{}],\"animations\":[{},{},{},{}],\"images\":[{},{},{},{},{}],"
            + "\"extensionsUsed\":[\"KHR_a\",\"KHR_b\",7],\"extensionsRequired\":[\"KHR_a\"]");

        Assert.AreEqual("PowerSharp tests", info.Generator);
        Assert.AreEqual((2, 3, 1, 4, 5), (info.Meshes, info.Nodes, info.Materials, info.Animations, info.Images));
        Assert.AreEqual("KHR_a KHR_b", string.Join(' ', info.ExtensionsUsed));
        Assert.AreEqual("KHR_a", string.Join(' ', info.ExtensionsRequired));
        Assert.IsNull(info.Bounds);
    }

    [TestMethod]
    public void Bounds_FollowTheNodesOfTheDefaultScene()
    {
        // The parent moves by (10,0,0) and scales by 2; the child turns a quarter around z: x' = -y, y' = x. The third node is in the other scene only.
        const string half = "0.7071067811865476";
        Model3DInfo info = Read(
            Mesh + ",\"scene\":1,\"scenes\":[{\"nodes\":[2]},{\"nodes\":[0]}],\"nodes\":[{\"translation\":[10,0,0],\"scale\":[2,2,2],\"children\":[1]},"
            + "{\"mesh\":0,\"rotation\":[0,0," + half + "," + half + "]},{\"mesh\":0,\"translation\":[-900,0,0]}]");

        Box3D bounds = info.Bounds!.Value;
        Assert.AreEqual(6, bounds.MinX, 1e-9);
        Assert.AreEqual(0, bounds.MinY, 1e-9);
        Assert.AreEqual(0, bounds.MinZ, 1e-9);
        Assert.AreEqual(10, bounds.MaxX, 1e-9);
        Assert.AreEqual(2, bounds.MaxY, 1e-9);
        Assert.AreEqual(6, bounds.MaxZ, 1e-9);
    }

    [TestMethod]
    public void Matrix_IsInColumnMajorOrder_AndTheFirstSceneIsTheDefault()
    {
        Model3DInfo info = Read(Mesh + ",\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0,\"matrix\":[1,0,0,0, 0,1,0,0, 0,0,-1,0, 5,6,7,1]}]");

        Assert.AreEqual(new Box3D(5, 6, 4, 6, 8, 7), info.Bounds);
    }

    [TestMethod]
    [DataRow("\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0,\"children\":[1]},{\"children\":[0,1,-1,99,\"a\"]}]", true, DisplayName = "cycle")]
    [DataRow("\"scene\":5,\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0}]", false, DisplayName = "no such scene")]
    [DataRow("\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":7}]", false, DisplayName = "no such mesh")]
    [DataRow("\"scenes\":[3],\"nodes\":[4]", false, DisplayName = "wrong types")]
    [DataRow("\"scenes\":{},\"nodes\":\"x\"", false, DisplayName = "no arrays")]
    public void DamagedScenes_EndTheWalk(string scene, bool hasBounds)
    {
        Model3DInfo info = Read(Mesh + "," + scene);

        Assert.AreEqual(1, info.Meshes);
        Assert.AreEqual(hasBounds ? new Box3D(0, 0, 0, 1, 2, 3) : null, info.Bounds);
    }

    [TestMethod]
    [DataRow("[0,0]")]
    [DataRow("[0,0,\"a\"]")]
    [DataRow("[0,0,1e999]")]
    [DataRow("null")]
    public void AccessorsWithoutAUsableMinimum_AreLeftOut(string min)
    {
        Model3DInfo info = Read(Mesh.Replace("[0,0,0]", min, StringComparison.Ordinal) + ",\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0}]");

        Assert.IsNull(info.Bounds);
    }

    [TestMethod]
    public void Limits_EmptyTheInformation_OrTheBounds()
    {
        const string scene = ",\"scenes\":[{\"nodes\":[0,1,2]}],\"nodes\":[{\"mesh\":0},{\"mesh\":0},{\"mesh\":0}]";

        Assert.AreEqual(3, Read(Mesh + scene, maxObjects: 3).Nodes);
        Assert.AreSame(Model3DInfo.Empty, Read(Mesh + scene, maxObjects: 2));

        // Two nodes of a mesh with two primitives are four boxes.
        const string twice = "\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0}},{\"attributes\":{\"POSITION\":0}}]}],\"accessors\":[{\"min\":[0,0,0],\"max\":[1,1,1]}],"
            + "\"scenes\":[{\"nodes\":[0,1]}],\"nodes\":[{\"mesh\":0},{\"mesh\":0}]";
        Assert.IsNull(Read(twice, maxObjects: 3).Bounds);
        Assert.IsNotNull(Read(twice, maxObjects: 4).Bounds);
    }

    [TestMethod]
    public void InvalidModel_HasNoInformation_AndTheReason()
    {
        byte[] data = Glb("{" + Asset + "}");
        data[0] = 0;

        Assert.AreSame(Model3DInfo.Empty, Model3DInfoReader.Read(new MemoryStream(data), out GlbValidationResult validation));
        Assert.AreEqual(GlbError.BadMagic, validation.Error);
        Assert.AreSame(Model3DInfo.Empty, Model3DInfoReader.Read(new MemoryStream(Glb("{" + Asset + ",\"a\":" + new string('[', 80) + new string(']', 80) + "}")), out validation));
        Assert.AreEqual(GlbError.InvalidJson, validation.Error);
    }

    [TestMethod]
    public void Model_IsReadFromThePositionOfTheStream()
    {
        byte[] model = Glb("{" + Asset + ",\"generatorless\":[]}");
        var stream = new MemoryStream([1, 2, 3, .. model]) { Position = 3 };

        Assert.AreEqual("PowerSharp tests", Model3DInfoReader.Read(stream, out _).Generator);
    }

    [TestMethod]
    public void Generator_WithHalfASurrogatePair_IsLeftOut()
    {
        Model3DInfo info = Model3DInfoReader.Read(new MemoryStream(Glb("{\"asset\":{\"version\":\"2.0\",\"generator\":\"\\uD800\"}}")), out _);

        Assert.IsNull(info.Generator);
    }
}
