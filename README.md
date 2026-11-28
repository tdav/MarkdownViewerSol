# markdown-viewer1

## Сборка на macOS

Нужны .NET SDK 11 и Xcode Command Line Tools (для Native AOT).

```bash
build/macos/make-app.sh
```

Скрипт собирает Native AOT под `osx-arm64`, складывает `artifacts/Leaflet.app` (иконка, `Info.plist` с типами Markdown,
ad-hoc подпись) и ставит его в `/Applications` (запущенный Leaflet перед этим закрывается). `--no-install` — только собрать.

Тесты: `dotnet test tests/mviewer.Tests`.

## Сборка для Windows

Native AOT собирает только под текущую ОС. Windows-версия собирается в GitHub Actions (`.github/workflows/release-windows.yml`):
при публикации релиза или вручную (Actions → Release Windows → Run workflow, указать тег) архив `Leaflet-<тег>-windows-x64.zip`
прикладывается к релизу. Локально на Windows: `dotnet publish mviewer.csproj -c Release -r win-x64`.
