using System.Numerics;
using Nitpick.Editor.Clips;
using Nitpick.Imaging;
using NUnit.Framework;

namespace Nitpick.Editor.Tests;

public sealed class CropMathTests
{
    private const int Width = 1920;
    private const int Height = 1080;

    [TestCase(500, 500, 503, 501)]
    [TestCase(1919, 1079, 1919.5f, 1079.5f)]
    [TestCase(1919, 1079, 1900, 1070)]
    [TestCase(0, 0, -50, -50)]
    public void Draw_TinyOrAtTheEdge_IsStillTheMinimumSizeInsideThePicture(float x, float y, float toX, float toY)
    {
        PixelRect crop = CropMath.Draw(new Vector2(x, y), new Vector2(toX, toY), null, Width, Height);

        Assert.That((crop.Width, crop.Height), Is.EqualTo((CropMath.MinimumSize, CropMath.MinimumSize)));
        AssertInside(crop);
    }

    [Test]
    public void Draw_UpAndLeftPastTheEdge_StopsAtTheEdgeAndKeepsTheStartCorner()
    {
        PixelRect crop = CropMath.Draw(new Vector2(800, 600), new Vector2(-300, -100), null, Width, Height);

        Assert.That(crop, Is.EqualTo(new PixelRect(0, 0, 800, 600)));
    }

    [TestCase(16f / 9)]
    [TestCase(9f / 16)]
    [TestCase(1f)]
    public void Draw_WithShape_KeepsItEvenWhenThePointerLeavesThePicture(float ratio)
    {
        PixelRect crop = CropMath.Draw(new Vector2(1000, 500), new Vector2(5000, 5000), ratio, Width, Height);

        Assert.That((float)crop.Width / crop.Height, Is.EqualTo(ratio).Within(0.01));
        Assert.That((crop.X, crop.Y), Is.EqualTo((1000, 500)));
        Assert.That(crop.Right == Width || crop.Bottom == Height, Is.True);
        AssertInside(crop);
    }

    [Test]
    public void Reshape_FullPictureToTall_IsTheLargestCenteredOne()
    {
        PixelRect crop = CropMath.Reshape(new PixelRect(0, 0, Width, Height), 9f / 16, Width, Height);

        Assert.That(crop, Is.EqualTo(new PixelRect(656, 0, 608, 1080)));
    }

    [Test]
    public void Reshape_CropTooSmallForTheShape_GrowsToTheMinimum()
    {
        PixelRect crop = CropMath.Reshape(new PixelRect(1856, 1016, 64, 64), 16f / 9, Width, Height);

        Assert.That(crop.Height, Is.EqualTo(CropMath.MinimumSize));
        Assert.That(crop.Width, Is.EqualTo(114));
        AssertInside(crop);
    }

    [Test]
    public void Move_PastTheEdge_KeepsTheSizeAndStaysInside()
    {
        PixelRect crop = CropMath.Move(new PixelRect(100, 100, 400, 300), new Vector2(5000, -5000), Width, Height);

        Assert.That(crop, Is.EqualTo(new PixelRect(1520, 0, 400, 300)));
    }

    [Test]
    public void Resize_CornerPastTheOppositeCorner_FlipsTheCrop()
    {
        var start = new PixelRect(500, 400, 200, 100);

        PixelRect crop = CropMath.Resize(start, handle: 4, new Vector2(300, 200), null, Width, Height);

        Assert.That(crop, Is.EqualTo(new PixelRect(300, 200, 200, 200)));
    }

    [TestCase(3, 1100, 300, 500, 400, 600, 200)]
    [TestCase(7, 300, 300, 300, 400, 400, 200)]
    [TestCase(1, 900, 100, 500, 100, 200, 500)]
    [TestCase(5, 900, 800, 500, 400, 200, 400)]
    public void Resize_EdgeWithoutShape_MovesOnlyThatEdge(
        int handle, float toX, float toY, int x, int y, int width, int height)
    {
        var start = new PixelRect(500, 400, 200, 200);

        PixelRect crop = CropMath.Resize(start, handle, new Vector2(toX, toY), null, Width, Height);

        Assert.That(crop, Is.EqualTo(new PixelRect(x, y, width, height)));
    }

    [Test]
    public void Resize_EdgeWithShape_GrowsTheOtherSideAroundTheMiddle()
    {
        var start = new PixelRect(500, 400, 200, 200);

        PixelRect crop = CropMath.Resize(start, handle: 3, new Vector2(900, 0), 1, Width, Height);

        Assert.That(crop, Is.EqualTo(new PixelRect(500, 300, 400, 400)));
    }

    [Test]
    public void Resize_EdgeWithShapeFarBeyondThePicture_IsLimitedByTheOtherSide()
    {
        var start = new PixelRect(0, 400, 200, 200);

        PixelRect crop = CropMath.Resize(start, handle: 3, new Vector2(9000, 0), 1, Width, Height);

        Assert.That(crop, Is.EqualTo(new PixelRect(0, 0, 1080, 1080)));
    }

    private static void AssertInside(PixelRect crop) =>
        Assert.That(crop.Intersect(new PixelRect(0, 0, Width, Height)), Is.EqualTo(crop));
}
