using System.Drawing;
using NUnit.Framework;

namespace Nitpick.App.Tests;

public sealed class TrayMenuTests
{
    private static readonly Rectangle Screen = new(3840, -1672, 2160, 3840);
    private static readonly Size Menu = new(300, 500);

    [TestCase(5900, 2100, 5600, 1600)]
    [TestCase(3900, 2100, 3900, 1600)]
    [TestCase(5900, -1600, 5600, -1600)]
    [TestCase(3840, -1672, 3840, -1672)]
    public void Place_AnyCorner_TouchesTheCursorAndStaysOnScreen(int cursorX, int cursorY, int x, int y)
    {
        Point place = TrayMenu.Place(new Point(cursorX, cursorY), Menu, Screen);

        Assert.That(place, Is.EqualTo(new Point(x, y)));
        Assert.That(Screen.Contains(new Rectangle(place, Menu)));
    }
}
