# WinFolders

Папки для рабочего стола Windows 10/11 в стиле Android / iOS с настраиваемой сеткой, прозрачностью, темами и GPU-шейдером **Liquid Glass**.

[![Живое HTTP-превью](https://img.shields.io/badge/Live%20Demo-Интерактивное%20превью%20(Liquid%20Glass)-2563EB?style=for-the-badge)](https://zero4kka.github.io/WinFolders/)
[![Скачать релиз](https://img.shields.io/badge/Download-WinFoldersSetup.exe-22C55E?style=for-the-badge)](https://github.com/zero4kka/WinFolders/releases/latest)

---

### Интерактивное превью прямо в браузере
Открыть живую демонстрацию с настоящими иконками, перетаскиванием, сеткой Windows и WebGL-шейдером **Liquid Glass**:
👉 **[https://zero4kka.github.io/WinFolders/](https://zero4kka.github.io/WinFolders/)**

---

### Основные возможности

* **Сетка как на Android / HyperOS**: `2×2`, `3×3`, `4×2` или произвольный размер (`2..6 × 2..6`). Нажатие по крупной иконке мгновенно запускает приложение; нажатие по мини-сетке или пустому месту внутри папки плавно раскрывает её.
* **Liquid Glass (GPU HLSL `ps_3_0`)**: оптическое преломление краёв линзы, лёгкая RGB-дисперсия, размытие и двухсторонний зеркальный блик поверх живых обоев (включая **Wallpaper Engine**).
  * Настройка частоты **FPS Liquid Glass (`5–60 FPS`)**.
  * Автоматическая пауза Liquid Glass при открытии полноэкранных игр и видео (`0%` нагрузки на ЦП).
* **Полная кастомизация**: любой цвет фона (пресеты и системная палитра), прозрачность `0%–100%`, радиус скругления углов, подложки иконок, неограниченное количество папок.
* **Минималистичный интерфейс в тему папки**: и окно настроек, и контекстное меню ПКМ динамически подстраиваются под цвет и светлую/тёмную тему каждой папки.
* **Выравнивание по сетке Windows**: привязка позиций папок к реальной сетке рабочего стола `SysListView32` с учётом DPI.
* **Настоящие иконки и ярлыки Windows**: перетаскивание `.exe`, `.lnk`, папок Windows, а также приложений из меню «Пуск» (Known Folder GUID, Squirrel и Microsoft Store/MSIX — с автоматическим извлечением чистых прозрачных `unplated` PNG-иконок).
* **Установщик в стиле папки**: `WinFoldersSetup.exe` с пошаговой `2×2`-папкой, выбором пути, настройкой автозапуска и регистрацией удаления в Windows.

---

### Установка

Скачайте установщик на странице **[Releases](https://github.com/zero4kka/WinFolders/releases/latest)**:
* **`WinFoldersSetup.exe`** — полностью автономный единый `.exe` (не требует установленного `.NET`, работает на любой Windows 10/11 x64).
* **`WinFoldersSetup-light.exe`** — сверхлёгкая версия (~490 КБ) для ПК, на которых уже установлен `.NET 9 Desktop Runtime`.

---

### Сборка из исходников

Требуется [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) на Windows:

```powershell
.\build.ps1
```

Скрипт соберёт `WinFolders`, упакует его в `src/WinFoldersSetup/Payload/payload.zip` и выпустит готовый установщик `WinFoldersSetup.exe`.

---

### Структура репозитория

```text
src/
  WinFolders/        # Основное WPF + Win32 + HLSL приложение
  WinFoldersSetup/   # Установщик в стиле папки + деинсталлятор (--uninstall)
docs/                # Интерактивное WebGL HTTP-превью (GitHub Pages)
build.ps1            # Скрипт полной сборки приложения и установщика
```
