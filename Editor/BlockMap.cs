using AvaloniaEdit.Document;
using Leaflet.Core;

namespace Leaflet.Editor;

/// <summary>
/// Вид каждой строки по блокам: обычный текст, ограда ``` или строка внутри блока кода,
/// шапка таблицы, её строка-разделитель и строки таблицы (GFM: шапка с «|», под ней разделитель с тем же числом столбцов,
/// дальше — непустые строки с «|»).
/// </summary>
public sealed class BlockMap
{
    public const byte Text = 0, Fence = 1, Code = 2, TableHead = 3, TableSep = 4, TableRow = 5;
    byte[] _kind = [];
    List<MermaidBlock> _mermaidBlocks = [];

    internal IReadOnlyList<MermaidBlock> MermaidBlocks => _mermaidBlocks;

    internal MermaidBlock? MermaidAt(int lineNumber)
    {
        int low = 0, high = _mermaidBlocks.Count - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            var block = _mermaidBlocks[middle];
            if (lineNumber < block.First) high = middle - 1;
            else if (lineNumber > block.Last) low = middle + 1;
            else return block;
        }
        return null;
    }

    public byte this[int lineNumber] => lineNumber >= 1 && lineNumber <= _kind.Length ? _kind[lineNumber - 1] : Text;
    public bool IsCode(int lineNumber) => this[lineNumber] is Fence or Code;
    public bool IsTable(int lineNumber) => this[lineNumber] >= TableHead;
    public int LineCount => _kind.Length;
    /// <summary>Строки-разделители таблиц (после <see cref="Rebuild"/>).</summary>
    public List<int> Separators { get; } = [];

    /// <summary>Первая и последняя строка таблицы, в которой стоит строка <paramref name="lineNumber"/>.</summary>
    public (int First, int Last) Table(int lineNumber)
    {
        int first = lineNumber, last = lineNumber;
        while (first > 1 && this[first] != TableHead) first--;
        while (last < _kind.Length && this[last + 1] is TableSep or TableRow) last++;
        return (first, last);
    }

    /// <returns>true, если разметка блоков изменилась.</returns>
    public bool Rebuild(TextDocument doc)
    {
        // Один проход по строке текста: обход doc.Lines с GetCharAt/IndexOf по строкам стоил ~1,2 мс на 5000 строк
        // на каждом Enter, проход по string — в разы меньше.
        string text = doc.Text;
        int count = doc.LineCount;
        var kind = new byte[count];
        var start = new int[count + 1];
        int n = 1;
        for (int o = 0; o < text.Length && n < count; o++)
        {
            char ch = text[o];
            if (ch == '\n') start[n++] = o + 1;
            else if (ch == '\r') { if (o + 1 < text.Length && text[o + 1] == '\n') o++; start[n++] = o + 1; }
        }
        start[count] = text.Length + 1;
        int End(int k) // конец строки без перевода
        {
            int e = k + 1 < count ? start[k + 1] : text.Length;
            if (k + 1 < count) { e--; if (e > start[k] && text[e - 1] == '\r' && text[e] == '\n') e--; }
            return e;
        }
        bool pipes = text.Contains('|');
        int openFenceLength = 0, mermaidStart = 0;
        char openFenceMarker = default;
        var mermaidBlocks = new List<MermaidBlock>();
        var hasPipe = pipes ? new bool[count] : null;
        for (int k = 0; k < count; k++)
        {
            int s = start[k], e = End(k);
            var line = text.AsSpan(s, e - s);
            int fenceLength = ReadFence(line, out var marker, out var info);
            if (openFenceLength == 0)
            {
                if (fenceLength >= 3 && (marker != '`' || !info.Contains('`')))
                {
                    kind[k] = Fence;
                    openFenceLength = fenceLength;
                    openFenceMarker = marker;
                    if (info.Equals("mermaid", StringComparison.OrdinalIgnoreCase)) mermaidStart = k + 1;
                }
            }
            else if (marker == openFenceMarker && fenceLength >= openFenceLength && info.IsEmpty)
            {
                kind[k] = Fence;
                if (mermaidStart != 0) mermaidBlocks.Add(new MermaidBlock(mermaidStart, k + 1));
                openFenceLength = mermaidStart = 0;
            }
            else kind[k] = Code;
            if (hasPipe != null) hasPipe[k] = text.AsSpan(s, e - s).Contains('|');
        }
        if (hasPipe != null)
            for (int k = 0; k < count; k++)
            {
                if (kind[k] != Text || !hasPipe[k]) continue;
                if (k > 0 && kind[k - 1] is TableSep or TableRow) kind[k] = TableRow;
                else if (k + 1 < count && kind[k + 1] == Text && hasPipe[k + 1]
                    && MdTable.IsHeader(text[start[k]..End(k)], text[start[k + 1]..End(k + 1)]))
                {
                    kind[k] = TableHead;
                    kind[k + 1] = TableSep;
                }
            }
        bool changed = !kind.AsSpan().SequenceEqual(_kind) || !_mermaidBlocks.SequenceEqual(mermaidBlocks);
        _mermaidBlocks = mermaidBlocks;
        _kind = kind;
        Separators.Clear();
        for (int k = 0; k < kind.Length; k++) if (kind[k] == TableSep) Separators.Add(k + 1);
        return changed;
    }

    internal static bool IsFenceMarker(char marker) => marker is '`' or '~';

    static int ReadFence(ReadOnlySpan<char> line, out char marker, out ReadOnlySpan<char> info)
    {
        int start = 0;
        while (start < line.Length && start < 3 && line[start] == ' ') start++;
        marker = start < line.Length ? line[start] : default;
        info = default;
        if (!IsFenceMarker(marker)) return 0;

        int end = start + 1;
        while (end < line.Length && line[end] == marker) end++;
        if (end - start >= 3) info = line[end..].Trim();
        return end - start;
    }
}

internal readonly record struct MermaidBlock(int First, int Last);
