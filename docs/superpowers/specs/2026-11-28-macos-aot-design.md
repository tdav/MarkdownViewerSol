# Leaflet на macOS: Native AOT, .app и установка в /Applications

## Зачем

Leaflet (mviewer) написан под Windows. Нужно, чтобы он собирался через Native AOT под macOS (arm64), устанавливался
в `/Applications` как обычное приложение и годился для ежедневной работы на Mac. Выбран «вариант Б»: не просто
выключить Windows-код, а дать аналоги для Mac.

## Цели

- `dotnet publish -r osx-arm64` (Native AOT) собирается без ошибок; на выходе `Leaflet.app`, установленный в `/Applications`.
- Приложение запускается и работает: открыть папку, редактировать, искать, экспорт HTML/PDF.
- `.md` открываются из Finder (двойной щелчок / «Открыть с помощью»), в том числе в уже запущенное окно.
- Вставка картинок и файлов из буфера (скриншот, файл из Finder) создаёт вложение, как на Windows.
- Удаление заметки отправляет её в Корзину macOS.
- Сочетания клавиш на Mac через ⌘ вместо Ctrl.
- Шрифты: системные шрифты Mac вместо Segoe UI / Consolas.

## Не цели

- Сборка под Intel (osx-x64) и универсальный бинарник; нотаризация и подпись Developer ID; .dmg.
- Нативное меню macOS в строке меню (кроме стандартного, что даёт Avalonia).
- Ярлык на рабочем столе — на Mac не нужен (Dock / Launchpad).

## Анти-цели

- Сломать сборку и поведение на Windows. Весь Windows-код остаётся, только под проверкой `OperatingSystem.IsWindows()`.

## Подход

Рассмотрены варианты: (А) только выключить Windows-код на Mac; (Б) выключить и дать аналоги для Mac;
(В) вынести платформенный код в отдельные реализации через интерфейсы. Выбран **Б** (решение пользователя).
Делается проверками `OperatingSystem.IsWindows()/IsMacOS()` в существующих классах, без новой абстракции:
мест мало, интерфейсы ради двух платформ не окупаются (моё решение).

## Что меняется (по местам)

| Место | Windows (как есть) | macOS |
|---|---|---|
| `Program.cs` `SupportedOSPlatform("windows")`, `MessageBoxW` | — | атрибут убрать; `--help`/`--version` печатают в консоль |
| `MainWindow.Shell.cs` DWM/GDI фон окна | под `IsWindows()` | не вызывается (на Mac нет белой вспышки) |
| `UI/WindowPlacement.cs` мониторы через user32 | под `IsWindows()` | мониторы из `Screens` Avalonia |
| `Core/FileAssoc.cs` реестр | под `IsWindows()` | привязка через `Info.plist` (`CFBundleDocumentTypes` для md/markdown); «сделать по умолчанию» — `LSSetDefaultRoleHandlerForContentType` (CoreServices) или открытие настроек; пункты меню, не имеющие смысла, скрываются |
| `Core/SingleInstance.cs` mutex + pipe | как есть | на Mac не нужен: файлы из Finder приходят в запущенное приложение через `IActivatableLifetime` (File activation) Avalonia → `OpenExternal` |
| `Core/WinClipboard.cs` | как есть | реализация через `IClipboard` Avalonia (форматы файлов и PNG/TIFF → PNG); вызывающий код в `MainWindow.Attach.cs` работает через общий фасад |
| `Core/Vault.cs` `SHFileOperation` (в корзину) | как есть | перемещение в `~/.Trash` (имя с суффиксом при совпадении) |
| `Core/DesktopShortcut.cs` | как есть | не вызывается |
| `UI/Keymap.cs` Ctrl, Meta игнорируется | как есть | ⌘ (Meta) работает как Ctrl; в подсказках «⌘» |
| `UI/Skin.cs`, `Core/PdfExport.cs`, `Core/Export.cs` шрифты | Segoe UI / Consolas | первыми в списках — `SF Pro`/`.AppleSystemUIFont`/`Helvetica Neue`, `Menlo`, `Apple Symbols`; Windows-шрифты остаются как запасные |
| `Core/Settings.cs` папка данных | `%AppData%\Leaflet` | `~/Library/Application Support/Leaflet` |
| `mviewer.csproj` | как есть | `RuntimeIdentifier` не фиксируется; MSVC-таргет уже под условием `win` |

## Сборка и установка

Скрипт `build/macos/make-app.sh`:
1. `dotnet publish -c Release -r osx-arm64` (PublishAot).
2. Собирает `Leaflet.app`: `Contents/MacOS/mviewer` + нативные `.dylib` (Skia, HarfBuzz, AvaloniaNative),
   `Contents/Info.plist` (bundle id `com.leaflet.mviewer`, document types), `Contents/Resources/leaflet.icns`
   (из `Assets/leaflet.png` через `sips` + `iconutil`).
3. Ad-hoc подпись `codesign --force --deep -s -`.
4. Копирует в `/Applications/Leaflet.app` (старую версию заменяет) и регистрирует в LaunchServices (`lsregister -f`).

## Проверка

- Сборка Release без ошибок и новых AOT/trim-предупреждений в изменённом коде.
- Запуск из `/Applications`, открыть папку с заметками, правка, сохранение.
- `open -a Leaflet some.md` — при закрытом и при открытом приложении.
- Вставка скриншота (⌘⇧⌃4 → ⌘V) и файла из Finder.
- Удаление заметки → файл в Корзине.
- Экспорт PDF со шрифтами Mac.
- Если в проекте есть `--selftest` — прогнать его.

## На усмотрение исполнителя

- Точная форма фасада буфера обмена (статический класс `Clipboard`-обёртка с синхронным API для Windows и асинхронным для Mac).
- Нужен ли P/Invoke в CoreServices для «по умолчанию» или достаточно подсказки «Finder → Свойства → Открыть в программе».
