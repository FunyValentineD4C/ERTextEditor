# ERTextEditor — Universal Elden Ring Text & Meme Mod Editor

Open-source desktop editor for creating custom / meme text mods for **Elden Ring** in **any of the 15 supported game languages** (`engus`, `rusru`, `zhocn`, `zhotw`, `jpnjp`, `deude`, `frafr`, `itait`, `korkr`, `polpl`, `porbr`, `spaar`, `spaes`, `thath`, `araae`).

Works directly with **Vanilla Elden Ring** (`Data0.bhd` / `Data0.bdt`) without needing UXM unpacking, and also supports **mod overlays** (Elden Ring Reforged, The Convergence, etc.).

## Features

- **Ocean Solitude × Chromatic Prism UI/UX:** Unified atmospheric header bar, dark custom controls/tables/scrollbars, zero duplicate toolbar controls, and a responsive 2-pane workspace.
- **Direct Vanilla Archive Reading:** Automatically locates your Steam `ELDEN RING\Game` folder and reads `.msgbnd.dcx` directly from `Data0.bhd` / `Data0.bdt`.
- **Automatic NPC Dialogue Speaker Linking:** Maps `TalkMsg` and `TalkMsg_FemalePC_Alt` lines across Base Game, Shadow of the Erdtree DLC, and mod `NpcName` tables, letting you search by character name, filter by speaker, and jump between an NPC's lines.
- **Multi-Mod 3-Way Merge & Seamless Co-op:** Layer multiple mod folders (`;`-separated such as Elden Ring Reforged + addons), track merge conflicts, and edit Seamless Co-op `locale/*.json` files with automatic `.orig` backups.
- **Profiles (`File -> Manage Profiles...`):** Multiple isolated edit profiles (clean or cloned across all languages) with automatic non-destructive migration of v1.3.0 `overrides_*.json` files into `Default`.
- **All 15 Game Languages + 15 UI Languages:** Edit any Elden Ring text language (`engus`, `rusru`, `zhocn`, `zhotw`, `jpnjp`, `deude`, `frafr`, `itait`, `korkr`, `polpl`, `porbr`, `spaar`, `spaes`, `thath`, `araae`) with instant UI switching in `Tools -> Interface Language`.
- **Power Editing & Translation Tools:** Multi-step Undo/Redo, Find & Replace (`Ctrl+H` with Regex & crash-risk guard), Diff Review (`Ctrl+D`), Add/Clone/Delete IDs (`Ctrl+N`), side-by-side Reference Language view, Missing ID import from `engus`, and JSON/CSV/WitchyBND XML import/export.
- **`regulation.bin` Param Inspector:** Read-only param hints (`Weapon`/`Armor`/`Talisman`/`Goods`/`Spell`/`Ash` stats and reverse links) plus unnamed param ID discovery (`Tools -> Unnamed IDs from regulation.bin...`).
- **Diagnostics & Crash Protection:** Live validation for printf (`%s`/`%d`), `{}` placeholders, and `<font>` tags, plus 1-click redacted diagnostic report export (`Tools -> Export Diagnostic Report...`).
- **GitHub Auto-Update Check (Optional):** Checks GitHub Releases for new versions (verifying `SHA256SUMS.txt`) and updates in place while preserving your `config.json`, profiles, and overrides (can be toggled off in *File -> Settings...*).
- **Fast Search & Linked Items:** Instant search across 120,000+ entries by word, item name, or numeric ID. Searching `"Rivers"` or `"реки"` shows both `WeaponName` and `WeaponCaption`, with 1-click tabs (`Name` / `Info` / `Caption`) and optional sync across weapon infusion duplicates.
- **Patch-Safe Workflow:** Your edits live per profile in `profiles/<id>/overrides_<lang>.json` (only your changed IDs). After a game update, just click **Build Mod** to rebuild clean `.msgbnd.dcx` files over the new patch.
- **DCX_KRAK & ZSTD Output:** Packages output with `DCX_KRAK` using your own local `oo2core_6_win64.dll` (fully compatible with ModEngine 2/3 and `upgrader.dll`), with automatic `DCX_ZSTD` fallback.
- **Clean & Zero Bundled Game Files:** No copyrighted game files, DLLs, or `.msgbnd` archives are distributed with this tool.

## Requirements

- Windows 10 / 11 (x64)
- [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)
- A legal PC copy of **Elden Ring** (`Data0.bhd`, `Data0.bdt`, `oo2core_6_win64.dll`)
- [ModEngine 2](https://github.com/soulsmods/ModEngine2) or [ModEngine 3](https://github.com/garyttierney/me3) to load the built `msg/` folder in offline/modded mode.

## Quick Start

1. Launch `ERTextEditor.exe`.
2. If your Elden Ring folder wasn't detected automatically, open **File -> Settings...** and select `ELDEN RING\Game` (you can also switch the UI language anytime via **Tools -> Interface Language**).
   - *(Optional)* To edit on top of Reforged + addons or another mod, set **Mod Overlay Folder** to one or more folders separated by `;` (e.g. `.../mod;.../addon`). Leave it blank for Vanilla.
3. Choose the **Game Language** (e.g. `engus`, `rusru`, `zhocn`, `jpnjp`, etc.) and optional **Profile** (`+` to create/clone).
4. Search for any phrase, item name, or ID, edit the replacement text, and press **Save Edit (Ctrl+S)**.
5. Click **Build Mod** — ready-to-use files are written to `build\msg\<lang>\`.
6. Load `build\` via ModEngine 2 (`mod`) or ModEngine 3 (`[[packages]]`).

## Building from Source

```powershell
dotnet publish src/ERTextEditor/ERTextEditor.csproj -c Release -r win-x64 --no-self-contained -o dist/ERTextEditor
```

GitHub Actions automatically builds and attaches `ERTextEditor-win-x64.zip` on tagged releases (`v*`).

---

## Краткая инструкция (RU)

Универсальный редактор текста для **Elden Ring** на всех 15 языках игры:
- Обновлённый тёмный интерфейс (**Ocean Solitude × Chromatic Prism**) без дублей на панели: профили (`+` и `Файл -> Управление профилями...`), язык игры и сборка всегда под рукой, язык интерфейса — в `Инструменты -> Язык интерфейса`.
- Работает напрямую с чистой игрой (`Data0.bhd` / `Data0.bdt`, без распаковки UXM), поверх нескольких модов через `;` (например, **Elden Ring Reforged** + аддоны) с трекингом конфликтов, а также с файлами `locale/*.json` для **Seamless Co-op**.
- Автоматическая привязка реплик NPC (`TalkMsg` / `TalkMsg_FemalePC_Alt`) к персонажам по базе, DLC и модам: поиск всех реплик по имени NPC, колонка говорящего, фильтр по персонажу и быстрая навигация по его диалогам.
- Содержит Undo/Redo, массовый поиск и замену (`Ctrl+H`), просмотр Diff (`Ctrl+D`), добавление/удаление ID (`Ctrl+N`), язык-ориентир, инспектор `regulation.bin`, импорт/экспорт (JSON/CSV/XML), проверку форматных тегов (`%s`/`%d`/`{}`/`<font>`) и сбор лог-отчёта в 1 клик.
- Ваши правки хранятся отдельно по профилям (с автоматическим переносом старых файлов `overrides_*.json` из v1.3.0 в профиль `Default`) — при обновлении игры достаточно нажать **Собрать мод**.
- На выходе собирает `DCX_KRAK` через ваш локальный `oo2core_6_win64.dll` (полная совместимость с ModEngine 2/3 и модом Upgrader).
