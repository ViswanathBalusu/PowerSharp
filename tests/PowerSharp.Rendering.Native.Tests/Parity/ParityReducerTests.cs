// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Rendering.Tests.Raster.Parity;
using PowerSharp.Testing;
using Path = System.IO.Path;

namespace PowerSharp.Rendering.Native.Tests.Parity;

/// <summary>The parity reducer with a core that is wrong from one command on (T26.13.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-NAT-002")]
public sealed class ParityReducerTests
{
    private const int Dpi = 72;
    private const int Wrong = 17;

    [TestMethod]
    public void Reduce_DivergenceAtCommand17Of40_FindsItAndKeepsItsScopes()
    {
        DisplayList page = Page();
        Assert.AreEqual(40, page.CommandCount);
        using FakeNativeApi api = WrongWith(static color => color == Wrong);

        ReducedPage reduced = Reduce(page, api)!;

        Assert.AreEqual(Wrong, reduced.Command.Index);
        Assert.IsFalse(reduced.IsWholePrefix);
        Opcode[] expected = [Opcode.PushTransform, Opcode.PushTransform, Opcode.FillPath, Opcode.PopTransform, Opcode.PopTransform];
        CollectionAssert.AreEqual(expected, reduced.Page.Commands.ToArray().Select(static command => command.Opcode).ToArray());
    }

    [TestMethod]
    public void Reduce_CommandThatIsWrongOnlyAfterOthers_KeepsThemAll()
    {
        // Wrong when command 5 and command 17 are both there.
        int seen = 0;
        using FakeNativeApi api = WrongWith(color => (seen |= color switch { 5 => 1, Wrong => 2, _ => 0 }) == 3, () => seen = 0);

        ReducedPage reduced = Reduce(Page(), api)!;

        Assert.AreEqual(Wrong, reduced.Command.Index);
        Assert.IsTrue(reduced.IsWholePrefix);
    }

    [TestMethod]
    public void Reduce_PageThatAgrees_GivesNothing()
    {
        using FakeNativeApi api = WrongWith(static _ => false);

        Assert.IsNull(Reduce(Page(), api));
    }

    [TestMethod]
    public void Write_ReducedPage_CanBeReadAgain()
    {
        using FakeNativeApi api = WrongWith(static color => color == Wrong);
        ReducedPage reduced = Reduce(Page(), api)!;
        string folder = Path.Combine(Path.GetTempPath(), "powersharp-reduced-" + Guid.NewGuid().ToString("N"));
        try
        {
            string file = reduced.Write(folder, "transform-fill");

            Assert.AreEqual("transform-fill.dl.txt", Path.GetFileName(file));
            Assert.AreEqual(reduced.ToText(), DisplayListTextWriter.ToText(DisplayListTextReader.Read(File.ReadAllText(file))));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static ReducedPage? Reduce(DisplayList page, FakeNativeApi api)
    {
        using var managed = new RasterParityBackend("managed");
        using var native = new RasterParityBackend("native", null, new RecordingFactory(api));
        return ParityReducer.Reduce(page, Dpi, managed, native);
    }

    // The core refuses a list without the wrong command, so that the managed rasterizer draws it, and paints anything else gray.
    private static FakeNativeApi WrongWith(Func<int, bool> isWrong, Action? begin = null)
    {
        var api = new FakeNativeApi();
        api.OnLoad = bytes =>
        {
            begin?.Invoke();
            DisplayList list = PsdlReader.Read(bytes);
            api.Paints = false;
            foreach (Command command in list.Commands)
            {
                if (command.Opcode == Opcode.FillPath && isWrong(Number(list, command)))
                {
                    api.Paints = true;
                }
            }

            api.RenderStatus = api.Paints ? PsStatus.Ok : PsStatus.Unsupported;
        };
        return api;
    }

    // The number of a command is the red of its paint.
    private static int Number(DisplayList list, Command command)
    {
        return (int)MathF.Round(((SolidPaint)list.Resources[command.AsFillPath().Paint]).Color.R * 255f);
    }

    // Commands 0 and 1 and 38 and 39 are the scopes; each of the others fills a square.
    private static DisplayList Page()
    {
        var builder = new DisplayListBuilder(new SizeF(40, 40));
        builder.PushTransform(Matrix3x2.CreateTranslation(1, 1));
        builder.PushTransform(Matrix3x2.CreateScale(0.5f));
        for (int i = 2; i < 38; i++)
        {
            PaintId paint = builder.AddPaint(new SolidPaint(new ColorF(i / 255f, 0, 0, 1)));
            builder.FillPath(AddSquare(builder, i), paint);
        }

        builder.PopTransform();
        builder.PopTransform();
        return builder.Build();
    }

    private static PathId AddSquare(DisplayListBuilder builder, float at)
    {
        return builder.AddPath(new PathBuilder().MoveTo(new Vector2(at, at)).LineTo(new Vector2(at + 4, at)).LineTo(new Vector2(at + 4, at + 4)).LineTo(new Vector2(at, at + 4)).Close().ToPath());
    }
}
