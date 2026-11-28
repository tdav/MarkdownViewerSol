# markdown-viewer1

## Сборка на macOS

Нужны .NET SDK 11 и Xcode Command Line Tools (для Native AOT).

```bash
build/macos/make-app.sh
```

Скрипт собирает Native AOT под `osx-arm64`, складывает `artifacts/Leaflet.app` (иконка, `Info.plist` с типами Markdown,
ad-hoc подпись) и ставит его в `/Applications` (запущенный Leaflet перед этим закрывается). `--no-install` — только собрать.

Тесты: `dotnet test tests/mviewer.Tests`.
