using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using Nitpick.Imaging;

namespace Nitpick.Prototype;

/// <summary>Renders one master image with every candidate curve and writes a comparison page.</summary>
internal static class CurveReport
{
    /// <summary>Writes the images and <c>index.html</c>, and returns the page's path.</summary>
    internal static string Write(string directory, LinearImage image)
    {
        HdrContent content = HdrContent.Analyze(image);
        Console.WriteLine($"{image.Width}x{image.Height}, SDR white {image.SdrWhiteNits:0} nits, " +
            $"peak {content.Peak * image.SdrWhiteNits:0} nits, HDR content: {(content.IsHdr ? "yes" : "no")}");

        (string File, string Title, ToneMapSettings Settings)[] variants =
        [
            ("exact.png", "Exact: SDR untouched, highlights roll to white", new(ToneCurve.Exact)),
            ("balanced.png", "Balanced: adapts to the scene's peak", new(ToneCurve.Balanced, content.Peak)),
            ("soft.png", "Soft: compresses highlights the most", new(ToneCurve.Soft, content.Peak)),
        ];

        var figures = new StringBuilder();
        foreach ((string file, string title, ToneMapSettings settings) in variants)
        {
            Save(directory, file, stream => PngWriter.WriteSrgb(
                stream, image.Width, image.Height, SdrRenderer.Render(image, settings), CompressionLevel.Optimal));
            AddFigure(file, title);
        }

        if (content.IsHdr)
        {
            Save(directory, "pq_hdr.png", stream => PngWriter.WritePq(
                stream, image.Width, image.Height, PqRenderer.Render(image), CompressionLevel.Optimal));
            AddFigure("pq_hdr.png", "PQ original: view on the HDR monitor");
        }

        string page = Path.Combine(directory, "index.html");
        File.WriteAllText(page, $$"""
            <!doctype html>
            <meta charset="utf-8">
            <title>Nitpick curves</title>
            <style>
              body { margin: 16px; background: #222; color: #ddd; font: 14px system-ui; }
              main { display: grid; grid-template-columns: repeat(auto-fit, minmax(640px, 1fr)); gap: 16px; }
              figure { margin: 0; }
              img { width: 100%; }
            </style>
            <main>
            {{figures}}</main>
            """);
        return page;

        void AddFigure(string file, string title) =>
            figures.AppendLine($"<figure><figcaption>{title}</figcaption><a href=\"{file}\"><img src=\"{file}\"></a></figure>");
    }

    private static void Save(string directory, string file, Action<Stream> write)
    {
        string path = Path.Combine(directory, file);
        var watch = Stopwatch.StartNew();
        using (FileStream stream = File.Create(path))
            write(stream);
        Console.WriteLine($"  {file,-16} {new FileInfo(path).Length / 1e6,6:0.0} MB  {watch.ElapsedMilliseconds,5} ms");
    }
}
