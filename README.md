# Thock for Windows

Механические звуки клавиатуры и мыши для Windows — порт [Thock](https://thockapp.com) для macOS.
Совместим с форматом кастомных саундпаков Thock (`config.json` + аудиофайлы) и официальным
реестром [kamillobinski/thock-soundpacks](https://github.com/kamillobinski/thock-soundpacks):
23 клавиатурных и 3 мышиных пака ставятся из встроенной библиотеки в один клик.

Один файл: `dist\ThockWin.exe` (~63 МБ, self-contained .NET 8, установленный .NET не нужен).

![Главное окно](docs/screenshot-main.png)

## Возможности

- **Звуки клавиш** через low-level хук (`WH_KEYBOARD_LL`) — только слушает, не блокирует ввод.
  Маппинг клавиш как в Thock (`KeyMapper.swift`): `a..z`, `0..9`, `space`, `tab`, `enter`, `del`,
  `esc`, `capsLock`, `shiftLeft/shiftRight`, `ctrlLeft`, `optionLeft/optionRight`, `command`,
  `arrLeft/Right/Up/Down`, `home/end/pgUp/pgDn`, `f1..f12`, знаки; нет клавиши в паке — берётся `default`.
- **Звуки мыши** (`WH_MOUSE_LL`): левая/правая кнопка, отдельные паки категории `mouse`
  (ключи `left` / `right`, `down` / `up`).
- **Кастомные саундпаки**: `%APPDATA%\ThockWin\Soundpacks\<любая папка>\config.json` + аудио рядом.
  Импорт папки или zip прямо из окна.
- **Реестр паков**: манифест с GitHub, установка zip в `Soundpacks\<uuid>`, удаление,
  авто-выбор первого пака категории. Вкладка «Библиотека» с офлайн-копией при отсутствии сети.
- **Звук как в оригинале**: случайный выбор из пула без повтора последнего файла;
  вариация высоты в полутонах (`rate = 2^(st/12)`), кубическая интерполяция Catmull-Rom;
  soft clipping (`limited = 0.7 + 0.3 * excess/(excess+0.3)` при пороге 0.7);
  `supportsKeyUp: false` — без звука на отпускание.
- **Настройки**: общая громкость, громкости клавиатуры и мыши, вариация высоты,
  звуки мыши вкл/выкл, смягчение пиков, игнор модификаторов, фильтр быстрых повторов (< 10 мс),
  автопауза при музыке/звуке из другого приложения и при использовании микрофона,
  пространственный звук (панорама по месту клавиши на клавиатуре), ширина пространства 15–60°,
  задержка вывода 20/40/80/120 мс, отпускание аудиоустройства после простоя (idle timeout),
  автозапуск при входе в Windows (автообновление пути при перемещении exe).
- **Тёмная тема**: без белых пятен, свои DarkCheckBox, DarkSlider, DarkSelect (выпадающие списки),
  тёмные скроллбары, тёмный заголовок окна (DWM immersive dark mode + DarkMode_Explorer),
  тёмное поле поиска с плейсхолдером.
- **Аудиоустройства**: выбор из Windows по умолчанию + всех WaveOut-устройств, сохраняется в settings.
- **Режим наушников**: HRTF-приближение (ITD по закону Вудворта до 0.6 мс + head-shadow ФНЧ на дальнее ухо)
  вместо plain pan.
- **Восстановление аудиовыхода**: при сбое/смене устройства `PlaybackStopped` → переоткрытие на новом
  устройстве (до 5 попыток), лог.
- **Библиотека**: «Установить все», «Удалить все», статус «установлено N из M».
- **Трей**: окно закрывается в трей, приложение продолжает играть; меню — открыть, вкл/выкл, выход.
  `--background` стартует тихо в трее без единого видимого окна.
- **Одна копия**: повторный запуск не плодит процессы — просит уже запущенную копию показать окно.
- **Логирование**: `%APPDATA%\ThockWin\log.txt` (ротация 1 МБ → log.old.txt), глобальные обработчики
  исключений, `--diag` показывает хвост лога.
- **Глобальный хоткей**: Ctrl+Alt+M («Клавиатура чистится»).
- **Экспорт/импорт/сброс настроек**: через вкладку «Звук».
- **Первый запуск**: на чистом `%APPDATA%` автоустановка Alpaca (клавиатура) + Orochi V2 (мышь), если есть сеть.
- **«О программе»**: версия 1.1.0, ссылки на thockapp.com и реестр, проверка обновлений по GitHub API,
  диагностика с путём лога.

![Звук](docs/screenshot-sound.png)
![Библиотека](docs/screenshot-library.png)

## Установка и запуск

```
dist\ThockWin.exe              обычный запуск (окно настроек + звук)
dist\ThockWin.exe --background тихо в трей (так прописывается автозапуск)
```

Данные приложения: `%APPDATA%\ThockWin\` (`Soundpacks\`, `settings.json`, `cmd\`).

## Кастомный саундпак

Положить в `%APPDATA%\ThockWin\Soundpacks\<папка>\config.json`, аудиофайлы — рядом:

```json
{
  "id": "23d8cf7b-f99b-49fc-ae84-3f99dc728ad9",
  "metadata": {
    "name": "My Switch",
    "brand": "Cherry MX",
    "author": "you",
    "category": "keyboard",
    "supportsKeyUp": true
  },
  "license": { "type": "MIT", "url": "https://..." },
  "sounds": {
    "default": { "down": ["1.wav", "2.wav"], "up": [] },
    "space":   { "down": ["21.wav"], "up": ["21-up.wav"] }
  }
}
```

- `category` по умолчанию `keyboard`, `supportsKeyUp` — `false`.
- В реестре 23 клавиатурных и 3 мышиных пака (Alpaca, Black ABS, Cherry MX, Orochi V2, Quack и т. д.).
- BOM и хвостовые запятые в `config.json` допускаются.
- WAV-декодер свой: PCM 8/16/24/32, float32/64, EXTENSIBLE, mono/stereo, любой sample rate.
  Все 1076 WAV из 26 паков реестра декодируются (проверяется самотестом).

Аудиофайлы паков распространяются под их лицензиями (см. `license` в `config.json`).

## CLI

```
ThockWin.exe ls [--json]                                  список установленных паков (как thock-cli)
ThockWin.exe set-soundpack <name|uuid> [--brand b] [--author a] [--mouse]
ThockWin.exe set-enabled true|false
ThockWin.exe --list [--json]
ThockWin.exe --set-soundpack <name|uuid> ...              (алиас)
ThockWin.exe --next | --prev | --toggle
ThockWin.exe --registry [--json]                          манифест реестра
ThockWin.exe --install <name|uuid|--all> [--mouse]        установить из реестра
ThockWin.exe --import <папка|zip>                         импорт своего пака
ThockWin.exe --test [--key space]                         проиграть звук
ThockWin.exe --render <key> <out.wav> [--pack name] [--up] [--pitch N] [--soft] [--volume V]
ThockWin.exe --pipe "set-soundpack <uuid>"                послать команду в \\.\pipe\thock
ThockWin.exe --autostart on|off
ThockWin.exe --idle-timeout <сек>
ThockWin.exe --log [clear]
ThockWin.exe --diag | --selftest | --dpi
```

Если ThockWin уже запущен, CLI-команды применяются к нему через `%APPDATA%\ThockWin\cmd\*.txt`
(опрос каждые 500 мс). Именованный канал `\\.\pipe\thock` принимает строки
`set-soundpack <uuid>` и `set-enabled true|false` — как `PipeListenerService` в macOS-версии.

## Сборка

Нужен .NET 8 SDK; в этом окружении он лежит в `tools\dotnet8\dotnet.exe`.

```
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

Публикует `dist\ThockWin.exe` (self-contained single-file, win-x64). Обычный `dotnet build`
не использовать для запуска: без установленного в систему .NET apphost не находит runtime.

## Проверки

```
ThockWin.exe --selftest                         # 114 проверок, 0 провалов (включая e2e мыши и HRTF)
powershell -File scripts\cli-tests.ps1          # CLI smoke
powershell -File scripts\live-test.ps1          # живой GUI + pipe + cmd-файлы
powershell -File scripts\bg-test.ps1            # --background не показывает окно
powershell -File scripts\screenshot.ps1 -Tab sound -Out docs\screenshot-sound.png
```

`--selftest` покрывает: маппинг клавиш, парсер config.json (BOM, хвостовые запятые),
декодирование всех WAV реестра, ресемплер, soft limiter, движок (fallback на `default`,
keyUp), манифест реестра, импорт папки/zip, панораму и ширину пространства, HRTF-приближение
(ITD по кросс-корреляции + тень головы), кэш реестра, экспорт/импорт/сброс настроек, лог,
парсер pipe-команд, настройки и end-to-end путь хук → AppCore → движок через `SendInput`
(клавиатура и мышь).

## Что не сделано / отличия от macOS

- Нет точного HRTF-объёмного звука (только приближение) и отдельных звуков «очистки клавиатуры»
  (режим «Клавиатура чистится» просто ставит звук на паузу).
- Автопауза при музыке/микрофоне — через WASAPI-сессии и состояние микрофона; точный список
  источников оригинала не воспроизводился.
- Реестр тянется с GitHub; без сети показывается последняя офлайн-копия манифеста (`registry-cache.json` с датой).
- Установщика нет: есть скрипт `scripts\build-installer.ps1` для Inno Setup, создающий
  `dist\ThockWin-Setup-1.1.0.exe` (если Inno Setup установлен; иначе portable zip).

## Установка (установщик)

Для создания установщика нужен Inno Setup. Скрипт `scripts\build-installer.ps1` создаёт
`dist\ThockWin-Setup-1.1.0.exe` — полноценный установщик с ярлыками в меню «Пуск» и автозапуске.
Если Inno Setup не установлен, создаётся portable zip-архив.
