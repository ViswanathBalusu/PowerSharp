// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Media;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-MED-001")]
[Requirement("IR-MED-005")]
[Requirement("IR-MED-006")]
public sealed class MediaFrameTests
{
    private static readonly TimeSpan s_second = TimeSpan.FromSeconds(1);
    private static readonly LinkedMedia s_link = new(new Uri("film.mp4", UriKind.Relative));

    [TestMethod]
    public void Frames_ArePictures_AndSealed()
    {
        Assert.AreEqual(typeof(PictureFrame), typeof(MediaFrame).BaseType);
        Assert.IsTrue(typeof(MediaFrame).IsAbstract);
        Assert.IsTrue(typeof(AudioFrame).IsSealed && typeof(AudioFrame).BaseType == typeof(MediaFrame));
        Assert.IsTrue(typeof(VideoFrame).IsSealed && typeof(VideoFrame).BaseType == typeof(MediaFrame));
        Assert.AreEqual((ShapeKind.Audio, MediaKind.Audio), (new AudioFrame(s_link).Kind, new AudioFrame(s_link).MediaKind));
        Assert.AreEqual((ShapeKind.Video, MediaKind.Video), (new VideoFrame(s_link).Kind, new VideoFrame(s_link).MediaKind));
        Assert.IsFalse(new VideoFrame(s_link).IsCameo);
    }

    [TestMethod]
    public void Values_AreImmutableRecordsOfTimes()
    {
        Assert.AreEqual(new MediaTrim(s_second, TimeSpan.Zero), new MediaTrim(s_second, TimeSpan.Zero));
        Assert.AreEqual(new MediaBookmark("a", s_second), new MediaBookmark("a", s_second));
        foreach (Type type in new[] { typeof(MediaTrim), typeof(MediaFade), typeof(MediaBookmark), typeof(AudioCdRange) })
        {
            foreach (System.Reflection.PropertyInfo property in type.GetProperties())
            {
                Assert.IsTrue(property.PropertyType == typeof(TimeSpan) || property.PropertyType == typeof(int) || property.PropertyType == typeof(string), type.Name + "." + property.Name);
                Assert.IsTrue(type.IsValueType || property.SetMethod!.ReturnParameter.GetRequiredCustomModifiers().Length == 1, "The property can only be initialized.");
            }
        }
    }

    [TestMethod]
    public void TrimAndFade_RefuseNegativeTimes()
    {
        var frame = new VideoFrame(s_link) { Trim = new MediaTrim(s_second, s_second), Fade = new MediaFade(s_second, TimeSpan.Zero) };

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.Trim = new MediaTrim(-s_second, TimeSpan.Zero));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.Trim = new MediaTrim(TimeSpan.Zero, -s_second));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.Fade = new MediaFade(-s_second, TimeSpan.Zero));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.Fade = new MediaFade(TimeSpan.Zero, -s_second));

        Assert.AreEqual(new MediaTrim(s_second, s_second), frame.Trim);
        Assert.AreEqual(new MediaFade(s_second, TimeSpan.Zero), frame.Fade);
    }

    [TestMethod]
    public void Clone_KeepsTheKindTheTimesAndThePicture()
    {
        var presentation = Presentation.Create();
        ShapeCollection shapes = presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes;
        var fill = new PictureFill(new Blip(), dpi: 96);
        var frame = new VideoFrame(s_link) { Name = "Film", Fill = fill, Trim = new MediaTrim(s_second, TimeSpan.Zero), Fade = new MediaFade(TimeSpan.Zero, s_second) };
        shapes.AttachLast(frame);

        VideoFrame clone = shapes.InsertClone(0, frame);

        Assert.AreEqual(frame.Trim, clone.Trim);
        Assert.AreEqual(frame.Fade, clone.Fade);
        Assert.AreEqual(fill, clone.Fill);
        Assert.AreNotEqual(frame.Id, clone.Id);
    }
}
