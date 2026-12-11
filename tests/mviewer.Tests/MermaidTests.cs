using System.Buffers.Binary;
using AvaloniaEdit.Document;
using Leaflet.Core;
using Leaflet.Editor;
using Meziantou.Framework.Imaging;
using Xunit;

namespace mviewer.Tests;

public sealed class MermaidTests
{
    [Fact]
    public void FindsClosedBlocksWithoutTreatingExamplesInsideCodeAsDiagrams()
    {
        var document = new TextDocument(
            "````md\r\n```mermaid\r\nignored\r\n```\r\n````\r\n" +
            "  ````Mermaid  \r\nflowchart LR\r\n```\r\nA --> B\r\n````\r\n" +
            "```mermaid\r\nflowchart LR\r\nA --> C\r\n```\r\n" +
            "```mermaid\r\nunclosed");
        var blocks = new BlockMap();

        blocks.Rebuild(document);

        Assert.Equal(new[] { new MermaidBlock(6, 10), new MermaidBlock(11, 14) }, blocks.MermaidBlocks);
        Assert.Null(blocks.MermaidAt(2));
        Assert.Equal(new MermaidBlock(6, 10), blocks.MermaidAt(9));
        Assert.Null(blocks.MermaidAt(15));
        Assert.Equal(BlockMap.Code, blocks[8]);
    }

    [Fact]
    public void MatchesTildeFencesAndIgnoresBacktickExamplesWithinThem()
    {
        var document = new TextDocument(
            "~~~markdown\n```mermaid\nflowchart LR\nA --> B\n```\n~~~\n" +
            "~~~~mermaid\nflowchart LR\nA --> C\n~~~~");
        var blocks = new BlockMap();

        blocks.Rebuild(document);

        Assert.Equal(new MermaidBlock(7, 10), Assert.Single(blocks.MermaidBlocks));
        Assert.Null(blocks.MermaidAt(2));
    }

    [Fact]
    public void ReclassifiesAnEditedFenceLanguage()
    {
        var document = new TextDocument("```text\nflowchart LR\nA --> B\n```");
        var blocks = new BlockMap();
        blocks.Rebuild(document);

        document.Replace(3, 4, "mermaid");

        Assert.True(blocks.Rebuild(document));
        Assert.Equal(new MermaidBlock(1, 4), Assert.Single(blocks.MermaidBlocks));
    }

    [Theory]
    [InlineData("flowchart LR\nA[Начало] --> B[Готово]")]
    [InlineData("sequenceDiagram\nparticipant A as Клиент\nparticipant B as Сервер\nA->>B: Запрос")]
    [InlineData("pie title Участники\n\"Клиенты\" : 7\n\"Команда\" : 2")]
    public void RendersSupportedTypesToPngInMemory(string source)
    {
        var diagram = MermaidRenderer.Render(source, 192);
        var png = Assert.IsType<MermaidImage>(diagram.Image).Png;

        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, png[..8]);
        Assert.InRange(BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)), 1, 192);
        Assert.True(BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)) > 0);
        Assert.Null(diagram.Error);
    }

    [Fact]
    public void PngLeavesTheDiagramCanvasTransparent()
    {
        const string source = "---\nconfig:\n  theme: dark\n  themeVariables:\n    background: '#334455'\n---\nflowchart LR\nA --> B";
        var result = MermaidRenderer.Render(source, 192);
        using var stream = new MemoryStream(Assert.IsType<MermaidImage>(result.Image).Png);
        using var image = Image.Load<Rgba32>(stream);

        Assert.Equal(0, image.Frames[0][0, 0].A);
    }

    [Fact]
    public void ChangesTheDefaultPaletteBetweenLightAndDarkEditorThemes()
    {
        const string source = "flowchart LR\nA[First] --> B[Second]";
        var light = Assert.IsType<MermaidImage>(MermaidRenderer.Render(source, 192, dark: false).Image);
        var dark = Assert.IsType<MermaidImage>(MermaidRenderer.Render(source, 192, dark: true).Image);

        Assert.False(light.Png.AsSpan().SequenceEqual(dark.Png));
    }

    [Fact]
    public void DrawsCyrillicGlyphsInTheNodeLabel()
    {
        const string source = "flowchart LR\nA[Начало]\nstyle A fill:#ffffff,stroke:#777777,color:#1133aa";
        var result = MermaidRenderer.Render(source, 400);
        using var stream = new MemoryStream(Assert.IsType<MermaidImage>(result.Image).Png);
        using var image = Image.Load<Rgba32>(stream);
        var frame = image.Frames[0];

        bool labelDrawn = Enumerable.Range(0, image.Height).Any(y =>
            Enumerable.Range(0, image.Width).Any(x => frame[x, y] == new Rgba32(0x11, 0x33, 0xaa, 0xff)));

        Assert.True(labelDrawn, "Expected the configured label color inside the rendered node.");
    }

    [Theory]
    [InlineData("unsupportedDiagram\nA --> B")]
    [InlineData("flowchart LR\nA[unterminated")]
    public void ReturnsADiagnosticWhenTheSourceCannotBeRendered(string source)
    {
        var diagram = MermaidRenderer.Render(source, 192);

        Assert.Null(diagram.Image);
        Assert.False(string.IsNullOrWhiteSpace(diagram.Error));
    }
}
