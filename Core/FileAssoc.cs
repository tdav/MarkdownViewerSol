using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Leaflet.Core;

/// <summary>
/// Регистрация типов файлов Markdown (.md, .markdown, .mdown, .mkd) в HKCU (права администратора не нужны).
/// Выполняется автоматически при первом запуске (флаг <c>assoc</c> в settings.ini), а также обновляет путь к exe, если папку перенесли.
/// В Windows 10/11 при отсутствии чужого UserChoice программа сразу становится обработчиком по умолчанию;
/// если в системе уже закреплена другая программа через защищённый UserChoice, открыть системный выбор можно через <see cref="OpenDefaultSettings"/>.
/// </summary>
static class FileAssoc
{
    public const string ProgId = "Leaflet.Markdown", LegacyAppKey = "Leaflet.exe", AppName = "Leaflet";
    public const string Capabilities = @"Software\Leaflet\Capabilities";
    public const string Classes = @"Software\Classes", RegisteredApps = @"Software\RegisteredApplications";
    public const string SettingsKey = "assoc";
    public static readonly string[] Extensions = [".md", ".markdown", ".mdown", ".mkd"];

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    [DllImport("shell32.dll")] static extern void SHChangeNotify(int eventId, uint flags, nint a, nint b);
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    [DllImport("shlwapi.dll", ExactSpelling = true)]
    static extern unsafe int AssocQueryStringW(int flags, int str, char* pszAssoc, char* pszExtra, char* pszOut, ref uint pcchOut);

    /// <summary>Можно ли снять привязку: на macOS она задаётся Info.plist приложения и не снимается.</summary>
    public static bool CanUnregister => OperatingSystem.IsWindows();

    /// <summary>Регистрирует типы файлов (Windows — реестр HKCU; macOS — делает Leaflet программой по умолчанию для .md).</summary>
    public static void Register(string exe)
    {
        if (OperatingSystem.IsWindows()) WinRegister(exe);
        else MacSetDefault();
    }

    public static void Unregister()
    {
        if (OperatingSystem.IsWindows()) WinUnregister();
    }

    /// <summary>Зарегистрированы ли типы файлов; на macOS — всегда (через Info.plist).</summary>
    public static bool IsRegistered() => !OperatingSystem.IsWindows() || WinIsRegistered();

    /// <summary>Открывается ли .md сейчас этой программой.</summary>
    public static bool IsDefault() => OperatingSystem.IsWindows() ? WinIsDefault() : MacIsDefault();

    /// <summary>Windows — страница «Приложения по умолчанию»; macOS — сразу назначает Leaflet программой для .md.</summary>
    /// <returns>false — на macOS назначить не удалось (исключений нет: вызывается прямо из кнопок).</returns>
    public static bool OpenDefaultSettings()
    {
        if (OperatingSystem.IsWindows()) { WinOpenDefaultSettings(); return true; }
        return MacSetter();
    }

    /// <summary>Назначение Листа программой для Markdown на macOS; в тестах подменяется, чтобы не трогать настройки системы.</summary>
    internal static Func<bool> MacSetter = () => OperatingSystem.IsMacOS() && MacFileAssoc.SetDefault();

    /// <summary>
    /// macOS, первый запуск: если Markdown ещё ничем не открывается — назначает Лист; true — показать предложение
    /// «сделать по умолчанию» (если для .md уже выбрана другая программа).
    /// </summary>
    static bool MacEnsureFirstRun(Settings settings)
    {
        if (!OperatingSystem.IsMacOS() || settings[SettingsKey] != null) return false;
        if (MacFileAssoc.CurrentHandler() == null) MacFileAssoc.SetDefault();
        settings[SettingsKey] = "1";
        settings.Save();
        return true;
    }

    static bool MacIsDefault() => OperatingSystem.IsMacOS() && MacFileAssoc.IsDefault();

    static void MacSetDefault()
    {
        if (OperatingSystem.IsMacOS() && !MacSetter()) throw new IOException(Loc.T("assoc.mac.fail"));
    }

    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "mviewer.exe");

    public static bool IsMarkdown(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        foreach (var ext in Extensions)
            if (path.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static string StripExt(string path)
    {
        foreach (var ext in Extensions)
            if (path.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) return path[..^ext.Length];
        return path;
    }

    /// <summary>
    /// Автоматическая регистрация при первом запуске (и обновление пути к exe, если программу переместили).
    /// Возвращает <c>true</c>, если выполнена первичная регистрация.
    /// </summary>
    public static bool EnsureFirstRun(Settings settings, string exe)
    {
        if (settings.ReadOnly) return false;
        if (!OperatingSystem.IsWindows()) return MacEnsureFirstRun(settings);
        try
        {
            if (settings[SettingsKey] == null)
            {
                WinRegister(exe);
                settings[SettingsKey] = "1";
                settings.Save();
                return true;
            }
            if (settings[SettingsKey] == "1" && !WinIsRegistered())
            {
                WinRegister(exe);
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        return false;
    }

    /// <param name="classes">Куда писать классы; в тестах — отдельная ветка вместо <see cref="Classes"/> (остальные пути — так же).</param>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static void WinRegister(string exe, string classes = Classes, string? regApps = RegisteredApps, string capabilities = Capabilities)
    {
        var hkcu = Registry.CurrentUser;
        string cmd = $"\"{exe}\" \"%1\"";
        string icon = $"\"{exe}\",0";
        string appKey = Path.GetFileName(exe);
        if (string.IsNullOrEmpty(appKey)) appKey = "mviewer.exe";

        using (var k = hkcu.CreateSubKey($@"{classes}\{ProgId}"))
        {
            k.SetValue(null, Loc.T("assoc.progid"));
            k.SetValue("FriendlyTypeName", Loc.T("assoc.progid"));
        }
        SetDefault(hkcu, $@"{classes}\{ProgId}\DefaultIcon", icon);
        using (var k = hkcu.CreateSubKey($@"{classes}\{ProgId}\shell\open"))
        {
            k.SetValue(null, Loc.T("assoc.open"));
            k.SetValue("FriendlyAppName", AppName);
        }
        SetDefault(hkcu, $@"{classes}\{ProgId}\shell\open\command", cmd);

        if (!appKey.Equals(LegacyAppKey, StringComparison.OrdinalIgnoreCase))
            hkcu.DeleteSubKeyTree($@"{classes}\Applications\{LegacyAppKey}", false);

        string app = $@"{classes}\Applications\{appKey}";
        using (var k = hkcu.CreateSubKey(app)) k.SetValue("FriendlyAppName", AppName);
        SetDefault(hkcu, $@"{app}\DefaultIcon", icon);
        SetDefault(hkcu, $@"{app}\shell\open\command", cmd);
        using (var k = hkcu.CreateSubKey($@"{app}\SupportedTypes"))
            foreach (var ext in Extensions) k.SetValue(ext, "");

        foreach (var ext in Extensions)
        {
            using (var k = hkcu.CreateSubKey($@"{classes}\{ext}"))
            {
                k.SetValue(null, ProgId);
                k.SetValue("Content Type", "text/markdown");
                k.SetValue("PerceivedType", "text");
            }
            using var ow = hkcu.CreateSubKey($@"{classes}\{ext}\OpenWithProgids");
            ow.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
        }

        // Список «Приложения по умолчанию»: программа появляется в выборе для .md / .markdown.
        using (var k = hkcu.CreateSubKey(capabilities))
        {
            k.SetValue("ApplicationName", AppName);
            k.SetValue("ApplicationDescription", Loc.T("assoc.desc"));
            k.SetValue("ApplicationIcon", icon);
            using var fa = k.CreateSubKey("FileAssociations");
            foreach (var ext in Extensions) fa.SetValue(ext, ProgId);
        }
        if (regApps != null) { using var k = hkcu.CreateSubKey(regApps); k.SetValue(AppName, capabilities); }
        Notify(classes);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static void WinUnregister(string classes = Classes, string? regApps = RegisteredApps, string capabilities = Capabilities)
    {
        var hkcu = Registry.CurrentUser;
        string appKey = Path.GetFileName(ExePath);
        hkcu.DeleteSubKeyTree($@"{classes}\{ProgId}", false);
        if (!string.IsNullOrEmpty(appKey))
            hkcu.DeleteSubKeyTree($@"{classes}\Applications\{appKey}", false);
        hkcu.DeleteSubKeyTree($@"{classes}\Applications\{LegacyAppKey}", false);

        foreach (var ext in Extensions)
        {
            using (var k = hkcu.OpenSubKey($@"{classes}\{ext}", true))
            {
                if (k?.GetValue(null) is string cur && cur == ProgId)
                    k.DeleteValue("", false);
            }
            using (var ow = hkcu.OpenSubKey($@"{classes}\{ext}\OpenWithProgids", true))
                ow?.DeleteValue(ProgId, false);
        }
        hkcu.DeleteSubKeyTree(capabilities, false);
        // Пустой родитель Software\Leaflet убираем.
        string parent = capabilities[..capabilities.LastIndexOf('\\')];
        using (var leaf = hkcu.OpenSubKey(parent))
        {
            if (leaf is { SubKeyCount: 0, ValueCount: 0 }) { leaf.Dispose(); hkcu.DeleteSubKey(parent, false); }
        }
        if (regApps != null) using (var k = hkcu.OpenSubKey(regApps, true)) k?.DeleteValue(AppName, false);
        Notify(classes);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static bool WinIsRegistered(string classes = Classes)
    {
        using var k = Registry.CurrentUser.OpenSubKey($@"{classes}\{ProgId}\shell\open\command");
        return k?.GetValue(null) is string s && s.Contains(ExePath, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Проверяет через оболочку Windows, открывается ли сейчас <paramref name="ext"/> именно этим исполняемым файлом.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static unsafe bool WinIsDefault(string ext = ".md")
    {
        const int ASSOCSTR_EXECUTABLE = 2;
        uint cch = 1024;
        char* buf = stackalloc char[(int)cch];
        fixed (char* pExt = ext, pOpen = "open")
        {
            if (AssocQueryStringW(0, ASSOCSTR_EXECUTABLE, pExt, pOpen, buf, ref cch) != 0 || cch <= 1)
                return false;
        }
        string resolved = new string(buf, 0, (int)cch - 1).Trim().Trim('\0', '"');
        if (resolved.Length == 0) return false;
        try
        {
            return string.Equals(Path.GetFullPath(resolved), Path.GetFullPath(ExePath), StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return string.Equals(resolved, ExePath, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Открывает страницу приложения в «Параметры Windows → Приложения по умолчанию» для подтверждения выбора в 1 клик.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static void WinOpenDefaultSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo($"ms-settings:defaultapps?registeredAppUser={Uri.EscapeDataString(AppName)}") { UseShellExecute = true });
        }
        catch
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:defaultapps") { UseShellExecute = true }); } catch { }
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static void SetDefault(RegistryKey root, string path, string value)
    {
        using var k = root.CreateSubKey(path);
        k.SetValue(null, value);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static void Notify(string classes)
    {
        if (classes == Classes) SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, 0, 0);
    }
}
