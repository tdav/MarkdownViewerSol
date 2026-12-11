using Meziantou.Framework.Diagrams;
using Meziantou.Framework.Imaging.Formats;
using Meziantou.Framework.Imaging.VectorGraphics;
using Meziantou.Framework.Mermaid;
using Meziantou.Framework.Imaging.Typography;

namespace Leaflet.Core;

internal sealed record MermaidImage(byte[] Png, double Width, double Height);

internal static class MermaidRenderer
{
    public const int MaxSourceLength = 64 * 1024;
    public const int MaxImageSide = 2048;

    static readonly Lazy<SceneImageOptions> Fonts = new(LoadFonts);

    public static (MermaidImage? Image, string? Error) Render(string source, int pixelWidth, bool dark = false)
    {
        if (source.Length > MaxSourceLength) return (null, Loc.T("mermaid.tooLarge"));

        try
        {
            var document = MermaidDocument.Parse(source, new MermaidParseOptions
            {
                DefaultTheme = dark ? DiagramTheme.Dark : DiagramTheme.Default,
            });
            var scene = document.Content.CreateScene(SceneImageRenderer.CreateMeasurer(Fonts.Value));
            if (!double.IsFinite(scene.Width) || !double.IsFinite(scene.Height) || scene.Width <= 0 || scene.Height <= 0)
                return (null, Loc.T("mermaid.invalidSize"));

            // The editor supplies the canvas color. Mermaid still supplies the diagram styles.
            scene.Background = null;
            double scale = Math.Min(2, Math.Min(Math.Min(pixelWidth, MaxImageSide) / scene.Width, MaxImageSide / scene.Height));
            var fonts = Fonts.Value;
            using var image = scene.ToImage(new SceneImageOptions
            {
                Scale = scale,
                Font = fonts.Font,
                BoldFont = fonts.BoldFont,
                ItalicFont = fonts.ItalicFont,
                BoldItalicFont = fonts.BoldItalicFont,
            });
            using var stream = new MemoryStream();
            image.Save(stream, new PngEncoder());
            return (new MermaidImage(stream.ToArray(), scene.Width, scene.Height), null);
        }
        catch (Exception exception)
        {
            return (null, exception.Message);
        }
    }

    static SceneImageOptions LoadFonts()
    {
        // The rasterizer's embedded font only covers Latin. Use a full installed
        // face for layout and rasterization so Cyrillic labels are drawn too.
        foreach (string family in new[] { "Arial", "Liberation Sans", "DejaVu Sans", "Segoe UI", "Helvetica Neue" })
        {
            try
            {
                if (Font.LoadInstalled(family) is not { } regular) continue;
                return new SceneImageOptions
                {
                    Font = regular,
                    BoldFont = Font.LoadInstalled(family, weight: 700),
                    ItalicFont = Font.LoadInstalled(family, isItalic: true),
                    BoldItalicFont = Font.LoadInstalled(family, weight: 700, isItalic: true),
                };
            }
            catch (Exception)
            {
                // An unreadable installed font can be skipped in favor of the next family.
            }
        }
        return new SceneImageOptions();
    }
}
