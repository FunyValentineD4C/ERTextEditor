# ERTextEditor v2.0.1

## English

### Added Features
- **Automatic NPC Dialogue Speaker Linking (`NpcDialogueMapper`):** Maps `TalkMsg` and `TalkMsg_FemalePC_Alt` dialogue lines to their speakers across Base Game, Shadow of the Erdtree DLC, and modded `NpcName` tables (~99.9% coverage, including split character ID ranges and boss dialogues).
- **Search by NPC Name:** Searching an NPC's name now returns all dialogue lines spoken by that character in one list.
- **Speaker UI & Navigation:** Added a **Speaker** column in the entry list, an NPC speaker filter dropdown, and an in-editor speaker context card with quick navigation between lines of the same NPC.
- **Live Speaker Refresh:** Automatically updates NPC speaker links when editing `NpcName` entries or switching profiles.
- **Full Localization:** Added localized NPC dialogue labels and tooltips across all 15 supported UI languages.

### Bug Fixes & Improvements
- **Edit Menu & Shortcuts:** Fixed all 6 **Edit** menu items (Undo, Redo, Find & Replace, Diff Review, Add Entry, Delete Entry) not responding to clicks, and fixed `Ctrl+A`, `Ctrl+Z`, and `Ctrl+Y` not targeting the active text box inside `SplitContainer`.
- **Safe Saves & Data Protection:** Upgraded override, profile manifest, and Seamless Co-op saves to atomic writes with disk flush, `IOException` retries, and automatic `.corrupt_*.bak` backups; sanitized language codes and Windows reserved device names (`CON`, `PRN`, `AUX`, `NUL`, `COM1-9`, `LPT1-9`).
- **Mod Layers & Seamless Co-op:** Added resilient `.orig` -> `.json` -> `english.json` fallback when loading Seamless Co-op locale JSON; preserved empty `.fmg` tables during multi-mod merges and disambiguated duplicate overlay folder names.
- **Oodle & Archive Parsers:** Hardened `OodleNative` (`SafeHandle`, typed `OodleCompressOptions`, buffer bounds checks, proper reuse/disposal) and added overflow and bounds checks across `DcxCodec`, `Bnd4Fmg`, `Bhd5Reader`, and `RegulationReader`.
- **Auto-Updater Hardening:** Enforced fail-closed `SHA256SUMS.txt` verification, download (200 MB) and extraction (500 MB) size limits, and safe recursive file replacement with error reporting.
- **Dialogs & Editor UX:** Fixed stale preview state and added a 2-second regex timeout in **Find & Replace**; fixed unsaved-changes rollback and Undo/Redo prompts, async Reference Language race conditions, `int.MaxValue` overflow in Add Entry, DPI sizing, and `AcceptButton`/`CancelButton` handling across dialogs.
- **Resource & Stability Fixes:** Eliminated GDI font handle leaks across panels and dialogs, prevented duplicate `ListView` header subclassing, and deferred window frame calls until `HandleCreated`.
- **Validation, Export & Diagnostics:** Fixed `TagBracket` false positives on unchanged `->`/`<`, added `%*d`/`%n`/`S`/`C`/`I64`/`I32` format specifier checks in `TextValidator`, fixed CSV/JSON import edge cases and illegal XML control character stripping in WitchyBND export, and fixed `DiagnosticLogger` locking and 0-byte log rotation.
- **Performance:** Optimized search normalization and archive header inspection using `[GeneratedRegex]`, `FrozenDictionary`/`FrozenSet`, `Span<char>`, and header-only `DcxCodec.PeekAlgorithm`.

---

## Русский

### Новые функции
- **Автоматическая привязка реплик NPC (`NpcDialogueMapper`):** сопоставляет строки `TalkMsg` и `TalkMsg_FemalePC_Alt` с говорящими персонажами по таблицам основной игры, DLC Shadow of the Erdtree и подключённых модов (покрытие ~99.9%, включая составные диапазоны ID и реплики боссов).
- **Поиск по имени NPC:** ввод имени персонажа в поиск сразу показывает полный список его реплик.
- **Колонка «Персонаж», фильтр и навигация:** добавлены колонка говорящего в списке строк, выпадающий фильтр по NPC и контекстная карточка персонажа в редакторе для быстрого перехода между его репликами.
- **Обновление связей на лету:** привязки говорящих автоматически пересчитываются при редактировании имён в `NpcName` и переключении профилей.
- **Локализация:** добавлен перевод всех элементов интерфейса для работы с репликами NPC на все 15 поддерживаемых языков.

### Устранённые ошибки и улучшения
- **Меню «Правка» и горячие клавиши:** исправлено срабатывание всех 6 пунктов меню «Правка» (Отменить, Повторить, Найти и заменить, Просмотр отличий, Добавить строку, Удалить строку), а также работа `Ctrl+A`, `Ctrl+Z` и `Ctrl+Y` внутри текстовых полей `SplitContainer`.
- **Надёжное сохранение и защита данных:** сохранение правок, манифеста профилей и локалей Seamless Co-op переведено на атомарную запись с `Flush(flushToDisk: true)`, 3 попытками при `IOException` и автоматическим бэкапом повреждённых JSON в `.corrupt_*.bak`; добавлена санитизация кодов языков и зарезервированных имён Windows (`CON`, `PRN`, `AUX`, `NUL`, `COM1-9`, `LPT1-9`).
- **Слои модов и Seamless Co-op:** добавлен устойчивый фолбэк `.orig` -> `.json` -> `english.json` при чтении локали Seamless Co-op; сохранены пустые таблицы `.fmg` при объединении модов и устранены конфликты одинаковых имён папок оверлеев.
- **Oodle и парсеры архивов:** усилена защита `OodleNative` (`SafeHandle`, типизированная структура `OodleCompressOptions`, проверка границ, переиспользование и освобождение ресурсов) и добавлены проверки границ и переполнений в `DcxCodec`, `Bnd4Fmg`, `Bhd5Reader` и `RegulationReader`.
- **Безопасность автообновления:** включена обязательная проверка `SHA256SUMS.txt`, лимиты размера загрузки (200 МБ) и распаковки (500 МБ), а также корректная рекурсивная замена файлов с отчётом об ошибках.
- **Диалоги и поведение редактора:** исправлено устаревание предпросмотра и добавлен 2-секундный таймаут regex в «Найти и заменить», исправлен откат несохранённых изменений и запросы подтверждения при Undo/Redo, устранены гонки при загрузке языка-ориентира, переполнение `int.MaxValue` при добавлении строки, масштабирование диалогов под DPI и клавиши `AcceptButton`/`CancelButton`.
- **Утечки и стабильность Windows-контролов:** устранены утечки GDI-шрифтов во всех панелях и диалогах, повторный сабклассинг заголовков `ListView` и преждевременные вызовы параметров окна до `HandleCreated`.
- **Валидация, экспорт и диагностика:** убраны ложные срабатывания `TagBracket` на неизменённых `->`/`<`, добавлена проверка `%*d`/`%n`/`S`/`C`/`I64`/`I32` в `TextValidator`, исправлены краевые случаи импорта CSV/JSON и очистка запрещённых XML-символов при экспорте WitchyBND, исправлена потокобезопасность и ротация пустых логов в `DiagnosticLogger`.
- **Производительность:** ускорены поиск и проверка заголовков архивов за счёт `[GeneratedRegex]`, `FrozenDictionary`/`FrozenSet`, `Span<char>` и быстрого чтения тега сжатия `DcxCodec.PeekAlgorithm`.
