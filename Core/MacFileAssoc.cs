using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Leaflet.Core;

/// <summary>
/// Программа по умолчанию для Markdown на macOS через LaunchServices. Сами типы файлов объявляет Info.plist приложения
/// (CFBundleDocumentTypes), здесь — только «открывать .md в Листе» и проверка, так ли это сейчас.
/// </summary>
[SupportedOSPlatform("macos")]
static partial class MacFileAssoc
{
    public const string BundleId = "com.leaflet.mviewer";
    /// <summary>UTI файлов .md / .markdown в macOS.</summary>
    public const string MarkdownUti = "net.daringfireball.markdown";
    const uint RolesAll = 0xFFFFFFFF; // kLSRolesAll

    const string CoreServices = "/System/Library/Frameworks/CoreServices.framework/CoreServices";
    const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [LibraryImport(CoreServices)] private static partial nint LSCopyDefaultRoleHandlerForContentType(nint contentType, uint role);
    [LibraryImport(CoreServices)] private static partial int LSSetDefaultRoleHandlerForContentType(nint contentType, uint role, nint bundleId);
    [LibraryImport(CoreFoundation)] private static unsafe partial nint CFStringCreateWithCharacters(nint alloc, char* chars, nint length);
    [LibraryImport(CoreFoundation)] private static partial nint CFStringGetLength(nint str);
    [LibraryImport(CoreFoundation)] private static unsafe partial void CFStringGetCharacters(nint str, CFRange range, char* buffer);
    [LibraryImport(CoreFoundation)] private static partial void CFRelease(nint obj);

    [StructLayout(LayoutKind.Sequential)] struct CFRange { public nint Location, Length; }

    /// <summary>Идентификатор программы, которая сейчас открывает Markdown; null — не назначена или узнать нельзя.</summary>
    public static string? CurrentHandler()
    {
        try
        {
            using var uti = new CFString(MarkdownUti);
            nint h = LSCopyDefaultRoleHandlerForContentType(uti.Handle, RolesAll);
            if (h == 0) return null;
            try { return ToManaged(h); } finally { CFRelease(h); }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    public static bool IsDefault() => string.Equals(CurrentHandler(), BundleId, StringComparison.OrdinalIgnoreCase);

    /// <summary>Делает Лист программой по умолчанию для Markdown; true — получилось.</summary>
    public static bool SetDefault()
    {
        try
        {
            using var uti = new CFString(MarkdownUti);
            using var id = new CFString(BundleId);
            return LSSetDefaultRoleHandlerForContentType(uti.Handle, RolesAll, id.Handle) == 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    static unsafe string ToManaged(nint str)
    {
        int len = (int)CFStringGetLength(str);
        if (len == 0) return "";
        var buf = new char[len];
        fixed (char* p = buf) CFStringGetCharacters(str, new CFRange { Location = 0, Length = len }, p);
        return new string(buf);
    }

    sealed class CFString : IDisposable
    {
        public nint Handle { get; private set; }
        public unsafe CFString(string s) { fixed (char* p = s) Handle = CFStringCreateWithCharacters(0, p, s.Length); }
        public void Dispose() { if (Handle != 0) { CFRelease(Handle); Handle = 0; } }
    }
}
