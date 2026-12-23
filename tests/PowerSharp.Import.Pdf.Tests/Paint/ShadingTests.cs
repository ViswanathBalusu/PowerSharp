// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Paint;

/// <summary>Tests of <see cref="ShadingReader"/> and <see cref="MeshReader"/> (T31.14.01). Shadings are object 5; meshes use 8 bits for everything and the range 0 to 255.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-240")]
public sealed class ShadingTests
{
    private const string Ramp = "<< /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >>";
    private const string MeshFormat = "/BitsPerCoordinate 8 /BitsPerComponent 8 /Decode [0 255 0 255 0 1] /ColorSpace /DeviceGray";

    private static PdfShading? Read(string dictionary, byte[]? data = null, PdfImportLimits? limits = null, Action<PdfTestDocument>? check = null)
    {
        using var document = PdfTestDocument.Page(string.Empty, string.Empty, limits, (dictionary, data));
        PdfShading? shading = new ContentInterpreter(document.Document).Shadings.Read(new PdfReference(5, 0), PdfDictionary.Empty);
        check?.Invoke(document);
        return shading;
    }

    private static string Points(IEnumerable<PdfPoint> points)
    {
        return string.Join(' ', points.Select(static p => string.Create(CultureInfo.InvariantCulture, $"{p.X:0.###},{p.Y:0.###}")));
    }

    [TestMethod]
    public void AxialShadings_AreRead()
    {
        var shading = (AxialShading)Read($"<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [1 2 3 4] /Domain [0.25 0.75] /Extend [true false] /Function {Ramp} /Background [0 1 0] /BBox [9 8 1 2] >>")!;

        Assert.AreEqual((new PdfPoint(1, 2), new PdfPoint(3, 4), 0.25, 0.75, true, false), (shading.Start, shading.End, shading.First, shading.Last, shading.ExtendStart, shading.ExtendEnd));
        Assert.AreEqual(new PdfRgb(0, 255, 0), shading.Background);
        Assert.AreEqual(new PdfRectangle(1, 2, 9, 8), shading.Box);
        Assert.AreEqual(new PdfRgb(204, 0, 51), shading.Color.Evaluate([0.2]));
    }

    [TestMethod]
    public void RadialShadings_AreReadWithAFunctionForEachComponent()
    {
        const string Up = "<< /FunctionType 2 /Domain [0 1] /N 1 >>";
        const string Down = "<< /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [0] /N 1 >>";
        var shading = (RadialShading)Read($"<< /ShadingType 3 /ColorSpace /DeviceRGB /Coords [1 2 3 4 5 6] /Function [{Up} {Down} {Up}] >>")!;

        Assert.AreEqual((new PdfPoint(1, 2), 3d, new PdfPoint(4, 5), 6d), (shading.Start, shading.StartRadius, shading.End, shading.EndRadius));
        Assert.AreEqual((0d, 1d, false, false), (shading.First, shading.Last, shading.ExtendStart, shading.ExtendEnd));
        Assert.AreEqual(new PdfRgb(51, 204, 51), shading.Color.Evaluate([0.2]));
    }

    [TestMethod]
    public void FunctionShadings_AreRead()
    {
        byte[] program = "{ 0 }"u8.ToArray();
        using var document = PdfTestDocument.Page(
            string.Empty, string.Empty, null,
            ("<< /ShadingType 1 /ColorSpace /DeviceRGB /Domain [0 2 0 4] /Matrix [2 0 0 2 1 1] /Function 6 0 R >>", null),
            ("<< /FunctionType 4 /Domain [0 2 0 4] /Range [0 1 0 1 0 1] >>", program));
        var shading = (FunctionShading)new ContentInterpreter(document.Document).Shadings.Read(new PdfReference(5, 0), PdfDictionary.Empty)!;

        Assert.AreEqual(new PdfRectangle(0, 0, 2, 4), shading.Domain);
        Assert.AreEqual(new PdfMatrix(2, 0, 0, 2, 1, 1), shading.Matrix);
        Assert.AreEqual(new PdfRgb(128, 64, 0), shading.Color.Evaluate([0.5, 0.25]), "The program leaves its inputs under a 0.");
    }

    [TestMethod]
    public void FreeTriangles_ReuseTheSideThatTheFlagNames()
    {
        // Triangle a b c, then d on the side b c, then e on the side of the first and last corner.
        byte[] data = [0, 0, 0, 0, 0, 10, 0, 51, 0, 0, 10, 102, 1, 10, 10, 153, 2, 20, 20, 255];
        var shading = (TriangleShading)Read($"<< /ShadingType 4 /BitsPerFlag 8 {MeshFormat} >>", data)!;

        Assert.AreEqual("0,0 10,0 0,10 10,10 20,20", Points(shading.Points));
        Assert.AreEqual("0 1 2 1 2 3 1 3 4", string.Join(' ', shading.Triangles));
        Assert.AreEqual("0 0.2 0.4 0.6 1", string.Join(' ', shading.Values.Select(static value => value.ToString("0.###", CultureInfo.InvariantCulture))));
        Assert.AreEqual(new PdfRgb(51, 51, 51), shading.Color.Evaluate([shading.Values[1]]));
    }

    [TestMethod]
    public void Lattices_BecomeTriangles()
    {
        byte[] data = [0, 0, 0, 1, 0, 0, 2, 0, 0, 0, 1, 0, 1, 1, 0, 2, 1, 0, 9, 9, 9];
        var shading = (TriangleShading)Read($"<< /ShadingType 5 /VerticesPerRow 3 {MeshFormat} >>", data)!;

        Assert.AreEqual("0 1 3 1 4 3 1 2 4 2 5 4", string.Join(' ', shading.Triangles), "Two rows; the vertex of a third one is not enough.");
    }

    [TestMethod]
    public void CoonsPatches_GetTheirInnerPoints()
    {
        // A square of side 30 whose sides are divided evenly: the inner points are the even grid too.
        var shading = (PatchShading)Read($"<< /ShadingType 6 /BitsPerFlag 8 {MeshFormat} >>", [0, .. Square(0, 0), 0, 51, 102, 153])!;

        Assert.AreEqual(1, shading.Count);
        Assert.AreEqual("0,0 0,10 0,20 0,30 10,0 10,10 10,20 10,30 20,0 20,10 20,20 20,30 30,0 30,10 30,20 30,30", Points(shading.Points));
    }

    // The boundary points of a square, from its lower left corner upwards and around.
    private static byte[] Square(byte x, byte y)
    {
        (int X, int Y)[] points = [(0, 0), (0, 10), (0, 20), (0, 30), (10, 30), (20, 30), (30, 30), (30, 20), (30, 10), (30, 0), (20, 0), (10, 0)];
        return [.. points.SelectMany(point => new[] { (byte)(x + point.X), (byte)(y + point.Y) })];
    }

    [TestMethod]
    [DataRow(1, "0,30 10,30 20,30 30,30", "0.2 0.4")]
    [DataRow(2, "30,30 30,20 30,10 30,0", "0.4 0.6")]
    [DataRow(3, "30,0 20,0 10,0 0,0", "0.6 0")]
    public void Patches_ReuseTheSideThatTheFlagNames(int flag, string side, string values)
    {
        byte[] rest = Square(100, 100)[8..];
        var shading = (PatchShading)Read($"<< /ShadingType 6 /BitsPerFlag 8 {MeshFormat} >>", [0, .. Square(0, 0), 0, 51, 102, 153, (byte)flag, .. rest, 204, 255])!;

        Assert.AreEqual(2, shading.Count);
        Assert.AreEqual(side, Points(shading.Points.Skip(16).Take(4)));
        Assert.AreEqual(values + " 0.8 1", string.Join(' ', shading.Values.Skip(4).Select(static value => value.ToString("0.###", CultureInfo.InvariantCulture))));
    }

    [TestMethod]
    public void TensorPatches_HaveTheirOwnInnerPoints()
    {
        var shading = (PatchShading)Read($"<< /ShadingType 7 /BitsPerFlag 8 {MeshFormat} >>", [0, .. Square(0, 0), 1, 2, 3, 4, 5, 6, 7, 8, 0, 0, 0, 0])!;

        Assert.AreEqual("1,2 3,4 7,8 5,6", Points([shading.Points[5], shading.Points[6], shading.Points[9], shading.Points[10]]), "The data goes around: p11, p12, p22, p21.");
    }

    [TestMethod]
    public void BitsAcrossBytes_AreRead()
    {
        // Flag 2 bits, coordinates 12 bits, a component of 4 bits: 30 bits, so each vertex ends with 2 unused ones.
        // 00 | 100000000000 | 111111111111 | 1000 | 11 is 20 03 FF E3.
        byte[] vertex = [0x20, 0x03, 0xFF, 0xE3];
        var shading = (TriangleShading)Read(
            "<< /ShadingType 4 /BitsPerFlag 2 /BitsPerCoordinate 12 /BitsPerComponent 4 /Decode [0 4095 0 1 0 15] /ColorSpace /DeviceGray >>", [.. vertex, .. vertex, .. vertex])!;

        Assert.AreEqual("2048,1 2048,1 2048,1", Points(shading.Points));
        Assert.AreEqual("8 8 8", string.Join(' ', shading.Values));
    }

    [TestMethod]
    public void AMesh_CanHaveAFunction()
    {
        var shading = (TriangleShading)Read(
            $"<< /ShadingType 4 /BitsPerFlag 8 /BitsPerCoordinate 8 /BitsPerComponent 8 /Decode [0 1 0 1 0 1] /ColorSpace /DeviceRGB /Function {Ramp} >>", [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 255])!;

        Assert.AreEqual(1, shading.Color.ValueCount);
        Assert.HasCount(3, shading.Values);
        Assert.AreEqual(new PdfRgb(0, 0, 255), shading.Color.Evaluate([shading.Values[2]]));
    }

    [TestMethod]
    public void DamagedMeshes_KeepWhatCanBeRead()
    {
        // A flag without a triangle before it starts a new one; the last vertex is cut off.
        var shading = (TriangleShading)Read(
            $"<< /ShadingType 4 /BitsPerFlag 8 {MeshFormat} >>", [2, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 1, 5], null, static document => Assert.AreEqual(1, document.Count("PS3104")))!;
        Assert.HasCount(3, shading.Triangles);
    }

    [TestMethod]
    public void LargeMeshes_EndAtTheLimit()
    {
        var limits = new PdfImportLimits { MaxOperatorsPerPage = 5 };
        var shading = (TriangleShading)Read($"<< /ShadingType 5 /VerticesPerRow 2 {MeshFormat} >>", new byte[300], limits, static document => Assert.AreEqual(1, document.Count("PS3119")))!;
        Assert.HasCount(5, shading.Points);
        Assert.HasCount(6, shading.Triangles);
    }

    [TestMethod]
    [DataRow("<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 1 1] >>", DisplayName = "No function")]
    [DataRow("<< /ShadingType 2 /ColorSpace /DeviceGray /Coords [0 0 1 1] /Function " + Ramp + " >>", DisplayName = "Three results for one component")]
    [DataRow("<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 1] /Function " + Ramp + " >>", DisplayName = "Three coordinates")]
    [DataRow("<< /ShadingType 3 /ColorSpace /DeviceRGB /Coords [0 0 -1 1 1 1] /Function " + Ramp + " >>", DisplayName = "A negative radius")]
    [DataRow("<< /ShadingType 1 /ColorSpace /DeviceRGB /Function " + Ramp + " >>", DisplayName = "One input for a function of the place")]
    [DataRow("<< /ShadingType 2 /ColorSpace /Pattern /Coords [0 0 1 1] /Function " + Ramp + " >>", DisplayName = "A pattern space")]
    [DataRow("<< /ShadingType 4 /ColorSpace /DeviceGray >>", DisplayName = "A mesh without data")]
    [DataRow("<< /ShadingType 8 /ColorSpace /DeviceGray >>", DisplayName = "An unknown type")]
    public void UnusableShadings_AreNotRead(string dictionary)
    {
        Assert.IsNull(Read(dictionary));
    }

    [TestMethod]
    [DataRow("/BitsPerFlag 3 /BitsPerCoordinate 8 /BitsPerComponent 8 /Decode [0 1 0 1 0 1]")]
    [DataRow("/BitsPerFlag 8 /BitsPerCoordinate 9 /BitsPerComponent 8 /Decode [0 1 0 1 0 1]")]
    [DataRow("/BitsPerFlag 8 /BitsPerCoordinate 8 /BitsPerComponent 24 /Decode [0 1 0 1 0 1]")]
    [DataRow("/BitsPerFlag 8 /BitsPerCoordinate 8 /BitsPerComponent 8 /Decode [0 1 0 1]")]
    [DataRow("/BitsPerFlag 8 /BitsPerCoordinate 8 /BitsPerComponent 8 /Decode [0 1e30 0 1 0 1]")]
    public void UnusableMeshFormats_AreNotRead(string entries)
    {
        Assert.IsNull(Read($"<< /ShadingType 4 /ColorSpace /DeviceGray {entries} >>", new byte[12]));
    }

    [TestMethod]
    public void ShadingMarks_AreClippedToTheBox()
    {
        using var run = new PdfContentRun(
            "2 0 0 2 0 0 cm /S sh /Bad sh", $"/Shading << /S << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 1 1] /Function {Ramp} /BBox [1 1 3 4] >> /Bad << /ShadingType 2 >> >>");
        var mark = (ShadingMark)run.Page.Marks.Single();

        Assert.AreEqual(new PdfRectangle(2, 2, 6, 8), mark.Clip!.Bounds);
        Assert.AreEqual(new PdfMatrix(2, 0, 0, 2, 0, 0), mark.Matrix);
        run.AssertReported(("PS3107", 1));
    }
}
