# ERTextEditor — Universal Elden Ring Text & Meme Mod Editor

Open-source desktop editor for creating custom / meme text mods for **Elden Ring** in **any of the 15 supported game languages** (`engus`, `rusru`, `zhocn`, `zhotw`, `jpnjp`, `deude`, `frafr`, `itait`, `korkr`, `polpl`, `porbr`, `spaar`, `spaes`, `thath`, `araae`).

Works directly with **Vanilla Elden Ring** (`Data0.bhd` / `Data0.bdt`) without needing UXM unpacking, and also supports **mod overlays** (Elden Ring Reforged, The Convergence, etc.).

## Features

- **Direct Vanilla Archive Reading:** Automatically locates your Steam `ELDEN RING\Game` folder and reads `.msgbnd.dcx` directly from `Data0.bhd` / `Data0.bdt`.
- **Mod Overlay Support:** Optionally point to a mod folder (such as Reforged's `mod` folder) to edit on top of that mod's strings.
- **All 15 Game Languages + 15 UI Languages:** Edit any Elden Ring text language (`engus`, `rusru`, `zhocn`, `zhotw`, `jpnjp`, `deude`, `frafr`, `itait`, `korkr`, `polpl`, `porbr`, `spaar`, `spaes`, `thath`, `araae`) with the editor UI automatically localized into all 15 languages. Each game language saves its own lightweight `overrides_<lang>.json` patch file.
- **GitHub Auto-Update Check (Optional):** Checks GitHub Releases for new versions (verifying `SHA256SUMS.txt`) and updates in place while preserving your `config.json` and `overrides_*.json` edits (can be toggled off in *Settings...*).
- **Fast Search & Linked Items:** Instant search across 120,000+ entries by word, item name, or numeric ID. Searching `"Rivers"` or `"реки"` shows both `WeaponName` and `WeaponCaption`, with 1-click tabs (`Name` / `Info` / `Caption`) and optional sync across weapon infusion duplicates.
- **Patch-Safe Workflow:** Your edits live in `overrides_<lang>.json` (only your changed IDs). After a game update, just click **Build Mod** to rebuild clean `.msgbnd.dcx` files over the new patch.
- **DCX_KRAK & ZSTD Output:** Packages output with `DCX_KRAK` using your own local `oo2core_6_win64.dll` (fully compatible with ModEngine 2/3 and `upgrader.dll`), with automatic `DCX_ZSTD` fallback.
- **Clean & Zero Bundled Game Files:** No copyrighted game files, DLLs, or `.msgbnd` archives are distributed with this tool.

## Requirements

- Windows 10 / 11 (x64)
- [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)
- A legal PC copy of **Elden Ring** (`Data0.bhd`, `Data0.bdt`, `oo2core_6_win64.dll`)
- [ModEngine 2](https://github.com/soulsmods/ModEngine2) or [ModEngine 3](https://github.com/garyttierney/me3) to load the built `msg/` folder in offline/modded mode.

## Quick Start

1. Launch `ERTextEditor.exe`.
2. If your Elden Ring folder wasn't detected automatically, click **Settings...** and select `ELDEN RING\Game`.
   - *(Optional)* To edit on top of Reforged or another mod, set **Mod Overlay Folder** to that mod's folder (e.g. `.../mod`). Leave it blank for Vanilla.
3. Choose the **Game Language** (e.g. `engus`, `rusru`, `zhocn`, `jpnjp`, etc.).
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

Универсальный редактор текста для **Elden Ring** на всех 15 языках игры.
- Работает напрямую с чистой игрой (`Data0.bhd` / `Data0.bdt`, без предварительной распаковки через UXM) и поверх модов вроде **Elden Ring Reforged**.
- Ваши правки хранятся отдельно в `overrides_<язык>.json` — при выходе патчей игры достаточно нажать **Собрать мод**, и все шутки перенесутся на новую версию.
- На выходе собирает `DCX_KRAK` через ваш локальный `oo2core_6_win64.dll` (полная совместимость с ModEngine 2/3 и модом Upgrader).
