# location3d — 3D Location Viewer, перенесённый из NEwModpanel

Самостоятельная копия просмотрщика NEwModpanel внутри Sky Inspector. Sky Inspector не зависит от установленного NEwModpanel и от моста MoonSugar (APIMoonSugar). С 1.10.19 код MoonSugar из копии удалён, а вариант «внешний NEwModpanel» убран из настроек.

Сохранено всё: Location Viewer (Native и ElderScrollsExplorer загрузчики, стриминг ячеек), **BOS** (`*_SWAP.ini`, переключение вкл/выкл без перезагрузки сцены, вкладка BOS), **Fitting Room** (локации и NIF), NIF Viewer, инспектор, статистика, деревья, live-edit, вода/частицы/ветер, карта (`map_view`), BSA/VFS.

## Источник
`X:\LastriumApp\25\MO\plugins\NEwModpanel`, снимок 2026-11-01 (после правок 2026-10-31: `location_link`, фиксы `plugins.txt`/приоритета модов).

## Что НЕ перенесено (и почему)
| Файл | Причина |
|---|---|
| `nif_preview/fast_draw_gl.cp313-win_amd64.pyd` | никогда не загружался: на `sys.path` первым стоит корневой `.pyd` |
| `build/…/fast_draw_gl…pyd` (412 КБ), `fast_draw_gl.old.pyd` | содержат FastNif/FastEsp, но Python-код использует только `DrawItem`, `UniformLocations`, `draw_batched_scene` — их даёт корневой `.pyd` (187 КБ) |
| `map_view/assets/textures.dat` (49 МБ) | идентичен `Sky Inspector/map/textures.dat`; `asset_bundle.py` берёт его оттуда |
| `tools/BSArch*.exe` кроме `BSArch64.exe`, `scratch/`, `_iter*`, `_smoke*`, логи, `.rar`, `test_results/` | не используются кодом |

Исходники нативного модуля (`nif_preview/native/*.cpp|h`, `build_extension.py`) перенесены для пересборки.

## Правки относительно NEwModpanel (держать при синхронизации)
1. `mo2_bridge/sky_inspector_client.py` (**новый**) — клиент моста Sky Inspector: `organizer.resolvePath` (кэш), `managedGame().dataDirectory()`, события `sse.on/start` — тот же интерфейс, что у MoonSugar `StandaloneClient`.
2. `nif_preview/loading_overlay.py` — `VfsLoaderThread(no_bridge, sky_inspector_bridge)`: мост Sky Inspector → офлайн-профиль (1.10.19: шаг MoonSugar и аргументы `ms_dir / bridge_url / host / port` удалены, как и жёсткие пути `C:\skyrim\…`); профиль через `build_profile_from_sky_inspector`; каталог Data от моста не перезаписывается `ProfileReader`.
3. `standalone_main.py` — аргумент `--sky-inspector-bridge=<имя>`; (1.10.19) удалены `_locate_moonsugar_dir` и аргументы `--plugin-dir / --bridge-url / --host / --port`.
4. `location_link.py` — имя сервера из `NIFVIEWER_LINK_NAME`, по умолчанию (1.10.19) `SkyInspector_LocationViewer_v1`. У NEwModpanel своё имя, поэтому оба окна живут параллельно.
5. `mo2_bridge/__init__.py` — экспорт `SkyInspectorBridgeClient`, `build_profile_from_sky_inspector`; (1.10.19) без `build_profile_from_moonsugar`.
6. `map_view/asset_bundle.py` — запасной путь к `Sky Inspector/map/textures.dat`.

7. `sky_inspector_viewer_window.py` (**новый**) — окно Sky Inspector без вкладки «📦 NIF Viewer» (`--location-only`): только Location Viewer + Map. Горячие клавиши NIF (W/R/L/Ctrl+O) не создаются — иначе `W` перехватывал бы движение камеры. `install_sky_inspector_integration()`: пути плагинов из `pluginMap` Sky Inspector, список ячеек из `cellData` Sky Inspector (вместо повторного полного скана ESP в GUI-потоке), камера → `cameraCell`, «Jump to mod» → `showMod`. `nif_preview/standalone.py` при этом не изменён.
8. `nif_preview/native/fast_draw.cpp`, `fast_esp.cpp/.h` — см. «Нативный модуль» ниже; `tests/` — сборка и тесты под Linux.
9. `nif_preview/location_esp_parser.py` — нативный путь `scan_exterior_cells_v2` (только при `NATIVE_API_VERSION >= 2`, первая ячейка сверяется с Python); метаданные CELL и слои LAND — «побеждает последний».
10. `nif_preview/nif_parser.py` — добавлен `NifFile.batch_load` (его вызывал `location_prefetcher`, метода не было).
11. `EspSupport/cell_parser.py` — `plugins.txt`: строки без `*` = выключенные плагины.
12. (1.10.20) `bsa_tools/bsa_client.py` — `bsarch_path()` / `reset_bsarch_path()` вместо фиксированного `BSARCH_EXE`; новый `bsa_tools/bsarch_fetch.py`; вызов `ensure_bsarch_async()` в `standalone_main.py`.

Правки 1–5 и 8–11 также внесены в сам NEwModpanel, поэтому эти файлы в обоих проектах совпадают (кроме п. 6).

## Совместимость
- С 1.10.18 кэши и настройки — свои: `%LOCALAPPDATA%\Sky Inspector\` (JSON-настройки один раз переносятся из `NEwModpanel`).
- С 1.10.19 MoonSugar не поддерживается: мост Sky Inspector или офлайн-режим по `ModOrganizer.ini`. Правки 2–5 при синхронизации с NEwModpanel больше не совпадают с ним дословно.

## Требования
Python **3.13** x64 (из-за `fast_draw_gl.cp313`), `PyQt6`, `PyOpenGL`, `numpy`; опционально `bethkit` (быстрое чтение BSA, иначе `tools/BSArch64.exe` или `tools/BSArch.exe` — последний с 1.10.20 загружается автоматически, `bsa_tools/bsarch_fetch.py`), `psutil`, `colorama`. Без `fast_draw_gl` рендер работает в медленном Python-режиме.

## Нативный модуль `fast_draw_gl`
**Состояние бинарников (найдено при ревью):**
| Файл | Отрисовка с ENB/билбордами | Парсеры (NIF/ESP/DDS/SIMD) |
|---|---|---|
| корневой `.pyd` 187 КБ (загружается) | ✅ | ❌ |
| `build/…pyd` 412 КБ, `fast_draw_gl.old.pyd` | ❌ | ✅ (с ошибками) |
| исходники `native/*.cpp` до правки | ❌ (Python падал бы с `AttributeError` после пересборки) | ✅ |

Исходник работающей версии отрисовки утерян; восстановлен по коду Python (`location_renderer_draw_objects.py`, `location_shaders.py`).

**Исправления и оптимизации (`NATIVE_API_VERSION = 2`):**
- `draw_batched_scene` принимает `list` без копирования: раньше pybind11 копировал все `DrawItem` каждый кадр, а кэш `inst_attrs_bound_to` писался в копии → атрибуты экземпляров переустанавливались на каждом объекте каждого кадра. Тест: 4 объекта — 93 GL-вызова/кадр → 39.
- Учёт привязанных текстур по юнитам, VAO/VBO; отвязка один раз в конце вместо после каждого объекта; сортировка учитывает `is_effect`, `glow_tex`. Удалён неиспользуемый указатель `glMultiDrawElementsIndirect`.
- Восстановлены поля `is_billboard`, `is_effect`, `is_enb_light_source`, `effect_color_*`, `enb_light_type` и униформы `isEffectShader`, `isEnbLightSource`, `effectBaseColor`, `u_enb_light_type`, `u_is_billboard`.
- `decompress_dds`, `parse_nif`: чтение `py::bytes` **после** освобождения GIL (неопределённое поведение) → буфер берётся под GIL.
- **Встроенный zlib-inflater (tinf) был неработоспособен**: `build_tree` хранил в `table[]` смещения вместо количеств кодов → любые сжатые записи распаковывались в мусор/SEGV. Плюс не было проверки переполнения `lengths[]`. Тест: 600/600 потоков (fixed/dynamic/stored, уровни 0–9) совпадают с zlib, повреждённые потоки не роняют процесс; оригинал падает.
- `parse_cell_refrs` (v1) не находил REFR (не заходил в GRUP 8/9), сканировал весь мир, `center_land` = последний LAND файла, FormID без MAST-ремапа. Добавлен `scan_exterior_cells_v2` — паритет с Python (тесты `test_parity.py`, `test_wired.py`), высоты бит-в-бит. Скорость: ~2× к Python-пути (Python уже отсекает блоки/подблоки; основная стоимость загрузки — NIF и текстуры).

**Почему `batch_parse_nif_files` не подключён:** `FastShapeData` не содержит флагов шейдера (по `SLSF1 0x40000000` включаются цвета вершин), ENB/билбордов, UV-анимации, эффектов — `_load_nif_to_gpu` их использует. Подмена = визуальные регрессии. Нужен перенос этих полей в `fast_nif.cpp`.

**Пересборка (Windows, Python 3.13 x64, MSVC Build Tools):**
```
cd Sky Inspector\location3d
py -3.13 -m pip install pybind11 setuptools
py -3.13 nif_preview\native\build_extension.py      # кладёт fast_draw_gl.cp313-win_amd64.pyd в текущую папку
```
Закройте окно 3D перед сборкой. Пока не пересобрано, работает старый `.pyd` (только отрисовка) — нативный скан ячеек просто не включается.
