using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Leaflet.Core;
using LogicalDirection = AvaloniaEdit.Document.LogicalDirection;

namespace Leaflet.Editor;

internal sealed class MermaidPreview
{
    const int CacheCapacity = 64;
    const long CacheByteLimit = 64L << 20;
    const double Padding = 6;

    readonly record struct RenderKey(string Source, int PixelWidth, bool Dark = false);

    sealed record Rendered(Bitmap? Bitmap, Size NaturalSize, string? Error)
    {
        public long LastUse { get; set; }
        public long Bytes => Bitmap is { } bitmap ? 4L * bitmap.PixelSize.Width * bitmap.PixelSize.Height : 0;
    }

    sealed record Shown(RenderKey Key, CollapsedLineSection Section, Rendered Render);

    readonly TextEditor _editor;
    readonly LivePreview _preview;
    readonly TextView _view;
    Dictionary<MermaidBlock, string?> _sources = [];
    readonly Dictionary<MermaidBlock, Shown> _shown = [];
    readonly Dictionary<RenderKey, Rendered> _cache = [];
    TextDocument? _document;
    int _generation;
    long _lastUse, _bytes;
    bool _rendering, _queued;
    bool _dark = !Skin.IsLight;
    double _width;

    int PixelWidth => (int)(Math.Clamp(Math.Ceiling(_width * 2 / 128), 1, 16) * 128);

    public MermaidPreview(TextEditor editor, LivePreview preview)
    {
        _editor = editor;
        _preview = preview;
        var area = editor.TextArea;
        _view = area.TextView;
        _view.ElementGenerators.Insert(0, new Generator(this));
        _view.VisualLinesChanged += (_, _) => QueueRender();
        _view.SizeChanged += (_, _) => QueueRender();
        _view.AttachedToVisualTree += (_, _) =>
        {
            Skin.Changed += ApplySkin;
            ApplySkin();
        };
        _view.DetachedFromVisualTree += (_, _) =>
        {
            Skin.Changed -= ApplySkin;
            ClearCache();
        };
        area.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
        area.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    internal static bool IsDiagram(VisualLine line) => line.Elements.FirstOrDefault() is DiagramElement;

    void ApplySkin()
    {
        bool dark = !Skin.IsLight;
        if (dark != _dark)
        {
            _dark = dark;
            UpdateCollapsed();
        }
        QueueRender();
    }

    public void SetDocument(TextDocument? document)
    {
        _generation++;
        foreach (var shown in _shown.Values) shown.Section.Uncollapse();
        _shown.Clear();
        _document = document;
        SourcesChanged();
    }

    public void SourcesChanged()
    {
        var sources = new Dictionary<MermaidBlock, string?>();
        if (_document is { } document)
        {
            foreach (var block in _preview.Blocks.MermaidBlocks)
            {
                int start = document.GetLineByNumber(block.First + 1).Offset;
                int length = document.GetLineByNumber(block.Last).Offset - start;
                sources.Add(block, length <= MermaidRenderer.MaxSourceLength ? document.GetText(start, length) : null);
            }
        }
        bool changed = sources.Count != _sources.Count ||
            sources.Any(pair => !_sources.TryGetValue(pair.Key, out var oldSource) || oldSource != pair.Value);
        _sources = sources;
        UpdateCollapsed(redraw: changed);
        QueueRender();
    }

    public void ActiveChanged(int oldLine, int newLine)
    {
        var before = _preview.Blocks.MermaidAt(oldLine);
        var after = _preview.Blocks.MermaidAt(newLine);
        if (before != after) DisplayChanged();
    }

    public void DisplayChanged()
    {
        UpdateCollapsed();
        QueueRender();
    }

    bool IsActive(MermaidBlock block) =>
        !_preview.ReadMode && _preview.ActiveLine >= block.First && _preview.ActiveLine <= block.Last;

    Rendered? Cached(RenderKey key) =>
        _cache.GetValueOrDefault(key) ?? _cache.GetValueOrDefault(new RenderKey(key.Source, 0));

    (RenderKey Key, Rendered Render)? BitmapFor(MermaidBlock block)
    {
        if (!_sources.TryGetValue(block, out var source) || source == null) return null;

        var key = new RenderKey(source, PixelWidth, _dark);
        if (_cache.TryGetValue(key, out var render) && render.Bitmap != null) return (key, render);

        // Keep the preceding bitmap scaled to the new width until its replacement is ready.
        // Expanding the source here could change whether the vertical scrollbar is needed.
        if (_shown.TryGetValue(block, out var shown) && shown.Key.Source == source && shown.Key.Dark == _dark &&
            _cache.ContainsKey(shown.Key))
            return (shown.Key, shown.Render);
        return null;
    }

    void UpdateCollapsed(bool redraw = false)
    {
        if (_document is not { } document || document != _view.Document) return;

        bool changed = false;
        foreach (var (block, shown) in _shown.ToArray())
        {
            if (!IsActive(block) && BitmapFor(block) is { } bitmap &&
                shown.Section.Start?.LineNumber == block.First + 1 && shown.Section.End?.LineNumber == block.Last)
            {
                if (shown.Key != bitmap.Key)
                {
                    _shown[block] = shown with { Key = bitmap.Key, Render = bitmap.Render };
                    changed = true;
                }
                continue;
            }

            shown.Section.Uncollapse();
            _shown.Remove(block);
            changed = true;
        }

        if (_width > 0)
        {
            foreach (var block in _sources.Keys)
            {
                if (IsActive(block) || _shown.ContainsKey(block) || BitmapFor(block) is not { } bitmap) continue;

                var section = _view.CollapseLines(document.GetLineByNumber(block.First + 1), document.GetLineByNumber(block.Last));
                _shown.Add(block, new Shown(bitmap.Key, section, bitmap.Render));
                changed = true;
            }
        }

        if (changed || redraw) _view.Redraw();
    }

    void QueueRender()
    {
        if (_queued || _sources.Count == 0 || !_view.IsAttachedToVisualTree()) return;
        _queued = true;
        Dispatcher.UIThread.Post(RenderVisible, DispatcherPriority.Background);
    }

    void RenderVisible()
    {
        _queued = false;
        if (_document == null || _document != _view.Document || _sources.Count == 0 || !_view.IsAttachedToVisualTree()) return;

        double width = _view.Bounds.Width;
        if (Math.Abs(_width - width) > 0.5)
        {
            _width = width;
            UpdateCollapsed(redraw: true);
        }

        if (_width <= 0 || !_view.VisualLinesValid) return;

        var visibleKeys = new HashSet<RenderKey>();
        RenderKey? pending = null;
        long visibleBytes = 0;
        int visibleCount = 0;
        foreach (var line in _view.VisualLines)
        {
            if (_preview.Blocks.MermaidAt(line.FirstDocumentLine.LineNumber) is not { } block || IsActive(block) ||
                !_sources.TryGetValue(block, out var source) || source == null) continue;

            var key = new RenderKey(source, PixelWidth, _dark);
            if (!visibleKeys.Add(key)) continue;

            if (Cached(key) is { } entry)
            {
                entry.LastUse = ++_lastUse;
                visibleCount++;
                visibleBytes += entry.Bytes;
            }
            else pending ??= key;
        }

        // Keep room for the next image without evicting another preview in the viewport.
        const long maxImageBytes = 4L * MermaidRenderer.MaxImageSide * MermaidRenderer.MaxImageSide;
        if (_rendering || pending is not { } request || visibleCount >= CacheCapacity ||
            visibleBytes + maxImageBytes > CacheByteLimit) return;

        _rendering = true;
        _ = RenderAsync(request, _generation);
    }

    async Task RenderAsync(RenderKey key, int generation)
    {
        var render = await Task.Run(() => CreateBitmap(MermaidRenderer.Render(key.Source, key.PixelWidth, key.Dark))).ConfigureAwait(false);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            _rendering = false;
            if (_generation == generation && key.PixelWidth == PixelWidth && key.Dark == _dark && _sources.ContainsValue(key.Source))
            {
                render.LastUse = ++_lastUse;
                _cache.Add(render.Bitmap == null ? new RenderKey(key.Source, 0) : key, render);
                _bytes += render.Bytes;
                var discarded = PruneCache();
                UpdateCollapsed(redraw: true);
                foreach (var bitmap in discarded) bitmap.Dispose();
            }
            else render.Bitmap?.Dispose();
            QueueRender();
        }, DispatcherPriority.Background);
    }

    static Rendered CreateBitmap((MermaidImage? Image, string? Error) result)
    {
        if (result.Image is not { } image) return new Rendered(null, default, result.Error);
        try
        {
            using var png = new MemoryStream(image.Png, writable: false);
            return new Rendered(new Bitmap(png), new Size(image.Width, image.Height), null);
        }
        catch (Exception exception)
        {
            return new Rendered(null, default, exception.Message);
        }
    }

    List<Bitmap> PruneCache()
    {
        var discarded = new List<Bitmap>();
        while (_cache.Count > CacheCapacity || _bytes > CacheByteLimit)
        {
            var oldest = _cache.MinBy(pair => pair.Value.LastUse);
            _cache.Remove(oldest.Key);
            _bytes -= oldest.Value.Bytes;
            if (oldest.Value.Bitmap is { } bitmap) discarded.Add(bitmap);
        }
        return discarded;
    }

    void ClearCache()
    {
        _generation++;
        foreach (var shown in _shown.Values) shown.Section.Uncollapse();
        _shown.Clear();
        _view.Redraw();
        foreach (var render in _cache.Values) render.Bitmap?.Dispose();
        _cache.Clear();
        _bytes = 0;
    }

    void OpenSource(int line)
    {
        _editor.TextArea.Caret.Offset = _document!.GetLineByNumber(line).Offset;
        _editor.TextArea.ClearSelection();
        _preview.RevealActiveLine();
        _editor.TextArea.Caret.BringCaretToView();
    }

    void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_preview.ReadMode || !_view.VisualLinesValid || !e.GetCurrentPoint(_view).Properties.IsLeftButtonPressed) return;
        var point = e.GetPosition(_view) + _view.ScrollOffset;
        var line = _view.GetVisualLineFromVisualTop(point.Y);
        if (line?.Elements.FirstOrDefault() is not DiagramElement diagram ||
            point.X < Padding || point.X > Padding + diagram.ImageSize.Width ||
            _preview.Blocks.MermaidAt(line.FirstDocumentLine.LineNumber) is not { } block) return;

        _editor.TextArea.Focus();
        OpenSource(block.First + 1 < block.Last ? block.First + 1 : block.First);
        e.Handled = true;
    }

    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_preview.ReadMode || e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Up or Key.Down) ||
            _document is not { } document || !_view.VisualLinesValid) return;

        var caret = _editor.TextArea.Caret;
        int direction = e.Key == Key.Down ? 1 : -1;
        if (_preview.Blocks.MermaidAt(caret.Line + direction) is not { } block || !_shown.ContainsKey(block)) return;

        var line = _view.GetOrConstructVisualLine(document.GetLineByNumber(caret.Line));
        var textLine = line.GetTextLine(caret.VisualColumn, caret.Position.IsAtEndOfLine);
        if (textLine != (direction > 0 ? line.TextLines[^1] : line.TextLines[0])) return;

        OpenSource(direction > 0 ? block.First : block.Last);
        e.Handled = true;
    }

    Size Fit(Size natural)
    {
        double scale = Math.Min(1, Math.Min(Math.Max(1, _width - 2 * Padding) / natural.Width,
            MermaidRenderer.MaxImageSide / natural.Height));
        return new Size(natural.Width * scale, natural.Height * scale);
    }

    sealed class Generator(MermaidPreview owner) : VisualLineElementGenerator
    {
        public override int GetFirstInterestedOffset(int startOffset)
        {
            if (CurrentContext.Document != owner._document) return -1;
            var line = CurrentContext.Document.GetLineByOffset(startOffset);
            if (owner._preview.Blocks.MermaidAt(line.LineNumber) is not { } block || block.First != line.LineNumber) return -1;

            if (startOffset == line.Offset && owner._shown.ContainsKey(block)) return startOffset;
            return owner.ErrorFor(block) != null ? line.EndOffset : -1;
        }

        public override VisualLineElement? ConstructElement(int offset)
        {
            var document = CurrentContext.Document;
            var line = document.GetLineByOffset(offset);
            if (owner._preview.Blocks.MermaidAt(line.LineNumber) is not { } block) return null;
            if (owner._shown.TryGetValue(block, out var shown) && shown.Render.Bitmap is { } bitmap)
            {
                int length = document.GetLineByNumber(block.Last).EndOffset - offset;
                return new DiagramElement(bitmap, owner.Fit(shown.Render.NaturalSize), length);
            }
            if (owner.ErrorFor(block) is not { } error) return null;

            var message = new FormattedText(Loc.T("mermaid.error", error), Loc.Culture, FlowDirection.LeftToRight,
                Skin.Mono, Skin.MonoSize, Skin.Mute)
            {
                MaxTextWidth = Math.Max(1, owner._width - 2 * Padding),
                MaxLineCount = 3,
                Trimming = TextTrimming.CharacterEllipsis,
            };
            return new NoticeElement(message);
        }
    }

    string? ErrorFor(MermaidBlock block)
    {
        if (!_sources.TryGetValue(block, out var source)) return null;
        if (source == null) return Loc.T("mermaid.tooLarge");
        return _cache.GetValueOrDefault(new RenderKey(source, 0))?.Error;
    }

    sealed class NoticeElement(FormattedText text) : FormattedTextElement(text, 0)
    {
        // FormattedTextElement's base implementation prepares a separate string-backed
        // TextLine even when a complete FormattedText has already been supplied.
        public override TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context) =>
            new FormattedTextRun(this, TextRunProperties);

        public override int GetNextCaretPosition(int visualColumn, LogicalDirection direction, CaretPositioningMode mode) => -1;
        public override bool IsWhitespace(int visualColumn) => true;
    }

    sealed class DiagramElement(Bitmap bitmap, Size imageSize, int documentLength) : VisualLineElement(1, documentLength)
    {
        public Size ImageSize => imageSize;

        public override TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context) =>
            new DiagramRun(bitmap, imageSize, TextRunProperties);

        sealed class DiagramRun(Bitmap bitmap, Size imageSize, TextRunProperties properties) : DrawableTextRun
        {
            public override TextRunProperties? Properties => properties;
            public override int Length => 1;
            public override Size Size => new(imageSize.Width + 2 * Padding, imageSize.Height + 2 * Padding);
            public override double Baseline => Size.Height;

            public override void Draw(DrawingContext context, Point origin) =>
                context.DrawImage(bitmap, new Rect(bitmap.Size), new Rect(origin + new Point(Padding, Padding), imageSize));
        }
    }
}
