# Thock for Windows — план

Цель: перенести на Windows то, что умеет mac-приложение Thock
(https://thockapp.com/docs/1.24.0/features/custom-soundpacks), в первую очередь —
**кастомные саундпаки**: та же папка, тот же `config.json`, те же имена клавиш,
те же звуки (пул звуков из официального реестра `kamillobinski/thock-soundpacks`).

Сайт thockapp.com из этой сети не открывается (DNS ведёт на 75.2.60.5, TCP 443
висит). Формат сверен по исходникам приложения:
`kamillobinski/thock` (Swift) и `kamillobinski/thock-soundpacks` (реестр, 23
клавиатурных + 3 мышиных пака).

## Что именно умеет оригинал (из исходников)

- Пользовательские паки лежат в папке `Soundpacks/<любая папка>/config.json` +
  аудиофайлы рядом. У нас будет `%APPDATA%\ThockWin\Soundpacks\...` (и
  кнопка «Открыть папку саундпаков»).
- `config.json`:
  ```json
  {
    "id": "uuid",
    "metadata": { "name": "...", "brand": "...", "author": "...",
                  "category": "keyboard|mouse", "supportsKeyUp": true },
    "license": { "type": "MIT", "url": "..." },
    "sounds": { "default": { "down": ["1.wav","2.wav"], "up": [] },
                "space":  { "down": ["21.wav"], "up": [] } }
  }
  ```
  `category` по умолчанию `keyboard`, `supportsKeyUp` по умолчанию `false`.
  Хвостовые запятые в JSON допускаются (CLI Thock их вырезает).
- Имена клавиш (KeyMapper.swift): `default`, `1..0`, `q..m`, `a..z`, `= - [ ] ; ' ,
  . / \ backtick`, `* / + - = . clear`, `tab space del esc capsLock ctrlLeft fn
  enter command shiftLeft shiftRight optionLeft optionRight`, `arrLeft/Right/Down/Up`,
  `home end pgUp pgDn`, `f1..f12`. Нет клавиши → берётся `default`.
- Клавиатура и мышь — отдельные категории и отдельные паки; у мыши ключи
  `left`/`right` с `down`/`up`.
- Звук: при нажатии случайный из `down`-пула, при отпускании — из `up`-пула
  (если `supportsKeyUp`), иначе тишина; pitch variation в полутонах (случайный
  сдвиг ±N полутонов, rate = 2^(st/12)); cubic-интерполяция при смене высоты.
- Soften Loud Peaks: порог 0.7, headroom 0.3, `limited = 0.7 + 0.3*(excess/(excess+0.3))`.
- Реестр: `manifest.json` из GitHub, скачивание zip, распаковка в
  `Soundpacks/<uuid>`, авто-выбор первого пака категории, удаление.
- Настройки оригинала: общая громкость, отдельные громкости клавиатуры и мыши,
  pitch variation, mouse sounds вкл/выкл, soften loud peaks, игнор модификаторов,
  фильтр быстрых повторов, idle timeout, автозапуск при входе.
- «Клавиши больше не печатают» — на Windows хук только слушает.

## Архитектура (Windows)

- **C# (.NET Framework 4.8, csc.exe из Windows)** — без установки SDK, один exe
  `ThockWin.exe` + `NAudio*.dll` (файлы WAV декодирую сам, NAudio для waveOut/
  WASAPI, MP3/прочих через MediaFoundation).
- `Hook.cs` — `SetWindowsHookEx(WH_KEYBOARD_LL)` + `WH_MOUSE_LL` (только
  наблюдение, `CallNextHookEx`), маппинг VK → имена Thock, автоподхват после
  возврата из сна/смены раскладки (Windows снимает хук по таймауту — хук
  переустанавливается по таймеру).
- `Audio.cs` — декодер WAV (PCM 8/16/24/32, float32/64, EXTENSIBLE, mono/stereo,
  любой sample rate), Catmull-Rom ресемплер, голоса с gain/pan/pitch, микс в
  float-буфер, soft clip, вывод через `WaveOutEvent` (DesiredLatency из настроек,
  default 60 ms) или `WasapiOut`; offline-рендер в WAV для тестов.
- `Soundpacks.cs` — загрузка `Soundpacks/*/config.json` (терпимо к BOM, хвостовым
  запятым, отсутствующему `up`), модель `Soundpack`/`SoundpackConfig` как в
  оригинале, выбор текущих паков категорий.
- `Registry.cs` — загрузка manifest, установка/удаление паков, прогресс.
- `Settings.cs` — `%APPDATA%\ThockWin\settings.json`, автозапуск (HKCU Run),
  «одна копия» (Mutex + `--toggle/--next/--prev/--set-soundpack NAME` CLI как у
  thock-cli).
- `Program.cs` — `--help`, `--list`, `--render` (синтез в WAV), `--run`, GUI по
  умолчанию.
- `MainForm.cs` — окно настроек (тёмная тема, карточки): библиотека паков
  клавиатуры и мыши (установленные + реестр + свои), выбор кликом, громкости,
  pitch, mouse по клику, soft clip, модификаторы, быстрый фильтр, «Клавиатура
  чистится» (пауза), тест-клавиша, открыть папку саундпаков, импорт папки/zip,
  сервис: автозапуск с Windows, скрыться в трей; иконка в трее (меню: вкл/выкл,
  паки, настройки, выход); без консольного окна (`/target:winexe`).

## Ночи по шагам

Ф0. Скелет: каталог `thock-win/`, PLAN.md, буфер сэмплов, тест-пак.
Ф1. Движок: WAV-декодер, ресемплер, микс, WaveOut, offline-рендер в WAV.
Ф2. Конфиг/модель: парсер config.json совместимый с Thock (все 26 паков
    реестра загружаются, ни одного отказа).
Ф3. Скачать все паки реестра, проверить загрузку каждого (клавиатура+мышь).
Ф4. Хук клавиатуры/мыши + маппинг VK → Thock-имена + smoke-тест событий.
Ф5. GUI-настройки + трей + CLI (`--list/--set/--next/--prev/--toggle`).
Ф6. Реестр: manifest → установка zip → распаковка → выбор; удаление.
Ф7. Импорт своей папки/zip, `config.json` с хвостовыми запятыми, BOM.
Ф8. Проверки: unit-тесты (маппинг, парсер, ресемплер, soft clip, выбор пака,
    fallback default/keyUp), offline-рендеры в WAV + спектры/пики, запуск exe
    живьём, окно скриншотом, трей.
Ф9. README.md + скрипт сборки `build.ps1`, скриншоты, отчёт.
