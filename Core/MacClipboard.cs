using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace Leaflet.Core;

/// <summary>Что лежит в буфере обмена для вставки вложением: текст (его вставляет редактор), файлы или картинка в PNG.</summary>
public sealed record ClipContent(bool HasText, string[] Files, byte[]? Png)
{
    public bool HasAttachment => !HasText && (Files.Length > 0 || Png != null);
}

/// <summary>Буфер обмена через Avalonia (macOS и другие системы без Win32): асинхронно, картинка перекодируется в PNG.</summary>
public static class MacClipboard
{
    public static async Task<ClipContent> ReadAsync(IClipboard clip)
    {
        if (await clip.TryGetTextAsync() is { Length: > 0 }) return new(true, [], null);
        if (await clip.TryGetFilesAsync() is { } items)
        {
            var files = items.Select(i => i.TryGetLocalPath()).OfType<string>().ToArray();
            if (files.Length > 0) return new(false, files, null);
        }
        if (await clip.TryGetBitmapAsync() is { } bmp)
        {
            using (bmp)
            {
                using var ms = new MemoryStream();
                bmp.Save(ms, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                return new(false, [], ms.ToArray());
            }
        }
        return new(false, [], null);
    }
}
