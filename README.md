# WinFolders

Папки для рабочего стола Windows 10/11 в стиле Android / iOS с настраиваемой сеткой, прозрачностью, темами и GPU-шейдером **Liquid Glass**.

[![Живое HTTP-превью](https://img.shields.io/badge/Live%20Demo-Интерактивное%20превью%20(Liquid%20Glass)-2563EB?style=for-the-badge)](https://zero4kka.github.io/WinFolders/)
[![Скачать релиз](https://img.shields.io/badge/Download-WinFoldersSetup.exe-22C55E?style=for-the-badge)](https://github.com/zero4kka/WinFolders/releases/latest)
[![Build & Test](https://github.com/zero4kka/WinFolders/actions/workflows/ci.yml/badge.svg)](https://github.com/zero4kka/WinFolders/actions/workflows/ci.yml)

---

### Интерактивное превью прямо в браузере
Живая демонстрация с настоящими иконками, перетаскиванием, сеткой Windows и WebGL-шейдером **Liquid Glass**:
👉 **[https://zero4kka.github.io/WinFolders/](https://zero4kka.github.io/WinFolders/)**

---

### Основные возможности

* **Сетка как на Android / HyperOS**: `2×2`, `3×3`, `4×2` или произвольный размер (`2..6 × 2..6`). Клик по крупной иконке сразу запускает приложение; клик по мини-сетке или пустому месту внутри папки плавно раскрывает её на `120 FPS`.
* **Liquid Glass (GPU HLSL `ps_3_0`)** — и в свёрнутой, и в раскрытой папке: оптическое преломление краёв линзы, RGB-дисперсия, размытие и двухсторонний зеркальный блик поверх живых обоев (включая **Wallpaper Engine**).
  * Единый общий таймер рендера для всех папок, настройка **FPS Liquid Glass (`5–60 FPS`)**.
  * Автоматическая пауза при полноэкранных играх/видео **и при перекрытии папки развёрнутым окном** (`0%` нагрузки на ЦП).
* **Удобное управление ярлыками**:
  * Drag & Drop перестановка иконок внутри раскрытой папки и перенос между разными папками.
  * Редактор ярлыка (ПКМ → «Изменить...»): смена названия, аргументов запуска и выбор собственной PNG/ICO-иконки.
  * Защита от дубликатов и корректная работа с меню «Пуск» Windows 11 (`.lnk`, Known Folder GUID, Squirrel и чистые `altform-unplated` иконки Microsoft Store/MSIX).
* **Надёжность в Windows**:
  * Выравнивание по реальной сетке `SysListView32` с визуальной подсветкой целевой ячейки при перетаскивании.
  * Автоматическое восстановление слоя рабочего стола после перезапуска `explorer.exe` (`TaskbarCreated`) и возврат папок на экран при отключении мониторов (`DisplaySettingsChanged`).
  * Экспорт и импорт конфигурации (`.json`), минималистичные диалоги и тосты в стиле папки.
* **Единый установщик в стиле папки**: один бинарник без дублирования `.NET`-рантайма (`~71 МБ` автономно вместо `136 МБ`), регистрация в «Установленных приложениях» Windows и встроенный деинсталлятор (`--uninstall`).

---

### Установка

Скачайте установщик на странице **[Releases](https://github.com/zero4kka/WinFolders/releases/latest)**:
* **`WinFoldersSetup.exe`** *(~71 МБ)* — полностью автономный единый `.exe` (не требует установленного `.NET`, работает на любой Windows 10/11 x64).
* **`WinFoldersSetup-light.exe`** *(~450 КБ)* — сверхлёгкая версия для ПК, на которых уже установлен `.NET 9 Desktop Runtime`.

---

### Сборка и тесты

Требуется [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) на Windows:

```powershell
# Автономный установщик (~71 МБ, без зависимостей)
.\build.ps1 -SelfContained

# Лёгкий установщик (~450 КБ, под .NET 9 Desktop Runtime)
.\build.ps1

# Запуск unit-тестов
dotnet test tests/WinFolders.Tests/WinFolders.Tests.csproj -c Release
```
