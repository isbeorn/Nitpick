using System.IO.Compression;
using Nitpick.Capture;
using Nitpick.Imaging;
using Windows.Graphics.Capture;

namespace Nitpick.Prototype;

/// <summary>Answers the open questions in DESIGN.md with windows of known colors on the real monitors.</summary>
internal sealed class HardwareCheck(GraphicsCaptureDevice device, IReadOnlyList<MonitorInfo> monitors, string directory)
{
    private const int BorderWidth = 8;

    private bool _allPassed = true;

    /// <summary>Runs every check and returns whether all passed.</summary>
    internal async Task<bool> RunAsync()
    {
        foreach (bool useDuplication in new[] { false, true })
        {
            Console.WriteLine(useDuplication ? "\nDesktop Duplication" : "\nWindows.Graphics.Capture");
            var capture = new DesktopCapture(device);
            string prefix = useDuplication ? "dda" : "wgc";
            await CheckSdrAsync(region => capture.Capture(monitors, region, useDuplication), prefix);
            await CheckHdrAsync(region => capture.Capture(monitors, region, useDuplication), prefix);
        }

        Console.WriteLine("\nCapture border");
        await CheckBorderAsync();
        return _allPassed;
    }

    #region Checks

    /// <summary>One SDR window across two monitors: exact colors, orientation, and no seam.</summary>
    private async Task CheckSdrAsync(Func<PixelRect, LinearImage> capture, string prefix)
    {
        if (FindSeam(monitors) is not { } seam)
        {
            Console.WriteLine("  SKIP  no HDR and SDR monitor share a vertical edge");
            return;
        }

        var window = new PixelRect(
            seam.X - SdrFixtureForm.PanelWidth, seam.Y, SdrFixtureForm.PanelWidth * 2, SdrFixtureForm.PanelHeight + FixtureForm.HeartbeatHeight);
        PixelRect region = window with { Height = SdrFixtureForm.PanelHeight };
        LinearImage? captured = null;
        FixtureForm.RunWith(() => new SdrFixtureForm(window), () => captured = capture(region));
        LinearImage image = captured!;

        byte[] sdr = SdrRenderer.Render(image, new ToneMapSettings(ToneCurve.Exact));
        string sdrPath = Path.Combine(directory, $"{prefix}-sdr.png");
        using (FileStream stream = File.Create(sdrPath))
            PngWriter.WriteSrgb(stream, image.Width, image.Height, sdr, CompressionLevel.Optimal);

        ushort[] decodedSdr = await WindowsPngDecoder.ReadRgba16Async(sdrPath);
        for (int panel = 0; panel < 2; panel++)
        {
            (int wrong, int worst) = CompareWithPattern(decodedSdr, image.Width, panel * SdrFixtureForm.PanelWidth);
            int total = SdrFixtureForm.PanelWidth * SdrFixtureForm.PanelHeight;
            Report(wrong == 0, $"{seam.Names[panel]}: {total - wrong} of {total} SDR pixels exact, worst error {worst}/255");
        }

        string pqPath = Path.Combine(directory, $"{prefix}-sdr_hdr.png");
        using (FileStream stream = File.Create(pqPath))
            PngWriter.WritePq(stream, image.Width, image.Height, PqRenderer.Render(image), CompressionLevel.Optimal);

        ushort[] pq = await WindowsPngDecoder.ReadRgba16Async(pqPath);
        double worstSeam = 0;
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < SdrFixtureForm.PanelWidth * 4; x++)
            {
                int left = y * image.Width * 4 + x;
                worstSeam = Math.Max(worstSeam, Math.Abs(Nits(pq[left]) - Nits(pq[left + SdrFixtureForm.PanelWidth * 4])));
            }
        }

        int white = ((image.Height - 1) * image.Width + 10) * 4;
        Report(worstSeam < 0.5, $"PQ seam: halves differ by at most {worstSeam:0.000} nits; white is {Nits(pq[white]):0.0} nits");
        Report(!HdrContent.Analyze(image).IsHdr, "SDR-only capture is not classified as HDR");
    }

    /// <summary>Known brightness in, decoded PQ brightness out.</summary>
    private async Task CheckHdrAsync(Func<PixelRect, LinearImage> capture, string prefix)
    {
        MonitorInfo? monitor = monitors.FirstOrDefault(m => m.ColorMode == MonitorColorMode.Hdr);
        if (monitor is null)
        {
            Console.WriteLine("  SKIP  no HDR monitor");
            return;
        }

        var window = new PixelRect(
            monitor.Bounds.X + 200, monitor.Bounds.Y + 200, HdrFixtureForm.PatternWidth, HdrFixtureForm.PatchSize + FixtureForm.HeartbeatHeight);
        PixelRect region = window with { Height = HdrFixtureForm.PatchSize };
        LinearImage? captured = null;
        FixtureForm.RunWith(() => new HdrFixtureForm(window), () => captured = capture(region));
        LinearImage image = captured!;
        RawCapture.Save(Path.Combine(directory, $"{prefix}-patches.npraw"), image);

        string path = Path.Combine(directory, $"{prefix}-patches_hdr.png");
        using (FileStream stream = File.Create(path))
            PngWriter.WritePq(stream, image.Width, image.Height, PqRenderer.Render(image), CompressionLevel.Optimal);

        ushort[] pq = await WindowsPngDecoder.ReadRgba16Async(path);
        for (int i = 0; i < HdrFixtureForm.Patches.Count; i++)
        {
            HdrPatch patch = HdrFixtureForm.Patches[i];
            int pixel = (HdrFixtureForm.PatchSize / 2 * image.Width + i * HdrFixtureForm.PatchSize + HdrFixtureForm.PatchSize / 2) * 4;
            (float R, float G, float B) actual = ColorMath.Bt2020ToBt709((float)Nits(pq[pixel]), (float)Nits(pq[pixel + 1]), (float)Nits(pq[pixel + 2]));
            float brightest = Math.Max(patch.R, Math.Max(patch.G, patch.B));
            float error = Math.Max(Math.Abs(actual.R - patch.R), Math.Max(Math.Abs(actual.G - patch.G), Math.Abs(actual.B - patch.B))) / brightest;
            Report(error < 0.005f, $"{patch.Name}: decoded {actual.R:0.0}, {actual.G:0.0}, {actual.B:0.0} nits, error {error:P2}");
        }

        Report(HdrContent.Analyze(image).IsHdr, "HDR capture is classified as HDR");
    }

    /// <summary>Looks for the border with the other API while a capture session runs.</summary>
    private async Task CheckBorderAsync()
    {
        Console.WriteLine($"  INFO  borderless access without a package: {await GraphicsCaptureAccess.RequestAccessAsync(GraphicsCaptureAccessKind.Borderless)}");
        MonitorInfo monitor = monitors[0];
        var strip = new PixelRect(monitor.Bounds.X, monitor.Bounds.Y, SdrFixtureForm.PanelWidth, SdrFixtureForm.PanelHeight + FixtureForm.HeartbeatHeight);

        // The fixture sits in the monitor's corner, so the pixels under a border are known.
        FixtureForm.RunWith(() => new SdrFixtureForm(strip), () =>
        {
            double shown = ChangedEdge(hideBorder: false);
            double hidden = ChangedEdge(hideBorder: true);
            Console.WriteLine($"  INFO  corner pixels changed with border requested: {shown:P1}, with border hidden: {hidden:P1}");
            if (shown < 0.01)
                Console.WriteLine("  ????  the border is invisible to Desktop Duplication, so this needs a look by eye: run 'border'");
            else
                Report(hidden < 0.01, "border can be hidden without a package");
        });

        double ChangedEdge(bool hideBorder)
        {
            using GraphicsCaptureMonitorSession session = device.Open(monitor, hideBorder);
            session.ReadFrame(TimeSpan.FromSeconds(2));
            Thread.Sleep(500);
            MonitorFrame frame = DuplicationCapture.Capture(monitor, TimeSpan.FromSeconds(2));
            var area = new PixelRect(strip.X, strip.Y, SdrFixtureForm.PanelWidth, BorderWidth);
            byte[] pixels = SdrRenderer.Render(RegionCompositor.Compose([frame], area, 200f), new ToneMapSettings(ToneCurve.Exact));
            int changed = 0;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                (byte r, byte g, byte b) = SdrFixtureForm.Expected(i / 4 % area.Width, i / 4 / area.Width);
                if (Math.Abs(pixels[i] - r) + Math.Abs(pixels[i + 1] - g) + Math.Abs(pixels[i + 2] - b) > 12)
                    changed++;
            }

            return changed / (double)(area.Width * area.Height);
        }
    }

    #endregion

    #region Helpers

    /// <summary>Finds where an HDR and an SDR monitor touch side by side.</summary>
    internal static (int X, int Y, string[] Names)? FindSeam(IReadOnlyList<MonitorInfo> monitors)
    {
        int needed = SdrFixtureForm.PanelHeight + FixtureForm.HeartbeatHeight;
        foreach (MonitorInfo left in monitors)
        {
            foreach (MonitorInfo right in monitors)
            {
                if (left.Bounds.Right != right.Bounds.X || (left.ColorMode == MonitorColorMode.Hdr) == (right.ColorMode == MonitorColorMode.Hdr))
                    continue;

                int top = Math.Max(left.Bounds.Y, right.Bounds.Y);
                int bottom = Math.Min(left.Bounds.Bottom, right.Bounds.Bottom);
                if (bottom - top >= needed)
                    return (right.Bounds.X, top + (bottom - top - needed) / 2, [left.FriendlyName, right.FriendlyName]);
            }
        }

        return null;
    }

    private static (int Wrong, int Worst) CompareWithPattern(ushort[] rgba16, int width, int offsetX)
    {
        int wrong = 0;
        int worst = 0;
        for (int y = 0; y < SdrFixtureForm.PanelHeight; y++)
        {
            for (int x = 0; x < SdrFixtureForm.PanelWidth; x++)
            {
                int i = (y * width + offsetX + x) * 4;
                (byte r, byte g, byte b) = SdrFixtureForm.Expected(x, y);
                int error = Math.Max(Math.Abs(rgba16[i] / 257 - r), Math.Max(Math.Abs(rgba16[i + 1] / 257 - g), Math.Abs(rgba16[i + 2] / 257 - b)));
                if (error > 0)
                    wrong++;
                worst = Math.Max(worst, error);
            }
        }

        return (wrong, worst);
    }

    private static double Nits(ushort code) => ColorMath.DecodePq(code / (double)ushort.MaxValue);

    private void Report(bool passed, string message)
    {
        _allPassed &= passed;
        Console.WriteLine($"  {(passed ? "PASS" : "FAIL")}  {message}");
    }

    #endregion
}
