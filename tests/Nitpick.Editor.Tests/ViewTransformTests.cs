using System.Numerics;
using Nitpick.Editor.Interaction;
using Nitpick.Editor.Model;
using NUnit.Framework;

namespace Nitpick.Editor.Tests;

public sealed class ViewTransformTests
{
    private static readonly Box Image = new(0, 0, 4000, 2000);

    [Test]
    public void Resize_InFitMode_FollowsWindowButNeverExceedsFullSize()
    {
        var view = new ViewTransform(Image, margin: 0, top: 0);

        view.Resize(new Vector2(1000, 1000));
        Assert.That(view.Zoom, Is.EqualTo(0.25f));
        view.Resize(new Vector2(2000, 2000));
        Assert.That(view.Zoom, Is.EqualTo(0.5f));
        view.Resize(new Vector2(9000, 9000));
        Assert.That(view.Zoom, Is.EqualTo(1f));
    }

    [Test]
    public void Fit_WithSpaceForControls_KeepsImageBelowThem()
    {
        var view = new ViewTransform(new Box(0, 0, 1000, 1000), margin: 10, top: 50);

        view.Resize(new Vector2(2000, 570));

        Assert.That(view.Zoom, Is.EqualTo(0.5f));
        Assert.That(Vector2.Transform(Vector2.Zero, view.Matrix).Y, Is.EqualTo(60));
        Assert.That(Vector2.Transform(new Vector2(0, 1000), view.Matrix).Y, Is.EqualTo(560));
    }

    [Test]
    public void Resize_AfterManualZoom_KeepsZoomAndCenter()
    {
        var view = new ViewTransform(Image, margin: 0, top: 0);
        view.Resize(new Vector2(1000, 1000));
        view.ZoomTo(2, new Vector2(300, 400));
        Vector2 center = view.ToImage(new Vector2(500, 500));

        view.Resize(new Vector2(1600, 700));

        Assert.That(view.Zoom, Is.EqualTo(2f));
        Assert.That(Vector2.Distance(view.ToImage(new Vector2(800, 350)), center), Is.LessThan(1));
    }

    [Test]
    public void ZoomTo_KeepsPointUnderCursor()
    {
        var view = new ViewTransform(Image, margin: 0, top: 0);
        view.Resize(new Vector2(1000, 1000));
        var cursor = new Vector2(700, 480);
        Vector2 before = view.ToImage(cursor);

        view.ZoomTo(1.5f, cursor);

        Assert.That(Vector2.Distance(view.ToImage(cursor), before), Is.LessThan(1));
    }

    [Test]
    public void SetArea_AfterCropInFitMode_Refits()
    {
        var view = new ViewTransform(Image, margin: 0, top: 0);
        view.Resize(new Vector2(1000, 1000));

        view.SetArea(new Box(1000, 500, 2000, 1500));

        Assert.That(view.Zoom, Is.EqualTo(1f));
        Assert.That(view.ToImage(new Vector2(500, 500)), Is.EqualTo(new Vector2(1500, 1000)));
    }

    [Test]
    public void Fit_AfterManualZoom_FollowsWindowAgain()
    {
        var view = new ViewTransform(Image, margin: 0, top: 0);
        view.Resize(new Vector2(1000, 1000));
        view.ZoomTo(3);

        view.Fit();
        view.Resize(new Vector2(2000, 2000));

        Assert.That(view.Zoom, Is.EqualTo(0.5f));
    }
}
