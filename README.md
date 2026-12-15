**Русский** | [English](README.en.md)

# DxTools

[![Скачать DxTools 1.0.5 для Windows x64](https://img.shields.io/badge/Download-DxTools--1.0.5--x64.msi-2ea44f?logo=windows&style=flat-square)](https://github.com/saraff-9EB1047A4BEB4cef8506B29BA325BD5A/DxTools/releases/download/v1.0.5/DxTools-1.0.5-x64.msi)

Страница продукта: <https://saraff-9eb1047a4beb4cef8506b29ba325bd5a.github.io/dxtool/>

DxTools — открытая утилита для Windows 11, повторяющая ключевые возможности
DisplayFusion: профили мониторов, мультимониторные панели задач, управление
окнами, обои, горячие клавиши, триггеры и скрипты.

- Лицензия: GNU GPL v2 (`GPL-2.0-only`)
- Платформа: Windows 11 22H2+ (x64; ARM64 — cross-build), .NET 10
- Последний опубликованный релиз: [1.0.5](https://github.com/saraff-9EB1047A4BEB4cef8506B29BA325BD5A/DxTools/releases/tag/v1.0.5).

## Скриншоты

![DxTools, кнопки в заголовке активного окна](docs/images/titlebar-overlay-ru.png)

![DxTools, профили окон](docs/images/settings-windows-ru.png)

![DxTools, горячие клавиши с цепочками и привязкой к приложению](docs/images/settings-hotkeys-ru.png)

![DxTools, обои и видео в заставке](docs/images/settings-wallpaper-ru.png)

![DxTools, профили мониторов, русский интерфейс](docs/images/settings-monitors-ru.png)

## Возможности

- установщик MSI (per-machine, x64 и ARM64) с лицензионным диалогом GPLv2;
- приложение в системном трее, окно настроек;
- профили мониторов: сохранение текущей конфигурации, применение,
  подтверждение с автоматическим откатом, авто-применение по набору мониторов;
- панель задач на дополнительных мониторах: AppBar, группировка окон по
  приложению, кнопки с иконками, активация/сворачивание, часы, замена панели
  задач Windows, скрытие для fullscreen, закреплённые приложения,
  DWM live-превью при наведении, автоскрытие;
- профили позиций окон: сохранение, применение и удаление;
- перенос активного окна между мониторами с учётом DPI и always-on-top;
- UIAccess helper для перемещения, закрепления и активации elevated-окон
  (активируется только при подписанном `DxTools.Helper.exe`);
- настраиваемые горячие клавиши через низкоуровневый keyboard hook,
  включая сочетания с Win, цепочки до четырёх шагов и привязку к приложению,
  с диалогом захвата;
- CLI-применение профилей дисплеев/окон и обоев;
- триггеры: запуск, смена дисплея, создание окна/процесса → профиль,
  обои, программа или C#-скрипт;
- кнопки активного окна: перенос на следующий монитор и «Поверх всех окон»
  с подсветкой включённого состояния; автоматическое и ручное размещение;
- сплиты монитора: сетка до 3×3 и snap hotkeys `Ctrl+Alt+1..4`;
- зеркало системного трея в popup на панели задач с live-обновлением и
  контекстными меню иконок по правому клику;
- отдельные overlay-панели задач для каждой ячейки сплита;
- контекстные меню кнопок панели задач: перенос окна на любой монитор
  (панели DxTools и Ctrl+ПКМ на основной панели Windows);
- профили иконок рабочего стола (save/apply/delete);
- переключение аудиоустройства по умолчанию;
- multi-monitor screensaver `DxTools.scr` с изображениями и видео из папки
  слайдшоу, включая предпросмотр в параметрах экрана блокировки;
- hotkeys навигации и переноса окон между виртуальными рабочими столами;
- контекстное меню Explorer: настройки, применение обоев и установка
  выбранного изображения обоями монитора под курсором;
- ARM64 cross-build, `DxTools-1.0.0-arm64.msi` и проверка административной
  установкой;
- SECURITY.md, `docs/signing.md` и скрипт подписи `build/sign.ps1`;
- обои на каждый монитор: композитное полотно, режимы Fill/Fit/Stretch/
  Center/Tile;
- слайдшоу обоев из папки с настраиваемым интервалом;
- `--exit` для корректного завершения работающего экземпляра;
- экспорт и импорт резервной копии настроек и профилей с восстановлением
  исходных файлов при сбое импорта;
- JSON-настройки с атомарной записью и восстановлением после повреждения;
- автозапуск при входе в систему;
- русский и английский интерфейс (переключение языка — после перезапуска);
- светлая/тёмная/системная тема;
- единственный экземпляр приложения, команда открытия настроек из второй копии;
- файловые логи и crash handler;
- безопасный режим (`--safe-mode`);
- нативная библиотека `DxTools.Native.dll` с C ABI v6, DisplayConfig, LL-hook и handshake.

UIAccess требует подписанного сертификатом `DxTools.Helper.exe`, установленного
в Program Files, и согласия пользователя при первом запуске. Без подписи
приложение работает в обычном режиме. Подпись релизов приостановлена по
решению от 23.11.2026: активной заявки и сертификата нет, сборки публикуются
без подписи. Заявка в SignPath Foundation была отложена из-за недостаточной
публичной известности, коммерческие OV-сертификаты недоступны заявителям из
Беларуси. К вопросу можно вернуться после роста известности; политика:
[CODE_SIGNING.md](CODE_SIGNING.md). Runtime-тест ARM64
отложен по бюджету; security review, soak-тест и UAC-проверки считаются
принятыми. Подробный план:
[spec.md](spec.md), политика безопасности: [SECURITY.md](SECURITY.md),
security review: [docs/security-review.md](docs/security-review.md),
release checklist: [docs/release-checklist.md](docs/release-checklist.md).

## Расположение кнопок окна

Включите «Кнопки в заголовке окон» в настройках DxTools. По умолчанию кнопки
располагаются рядом со штатными, если там достаточно свободного места. Иначе
они отображаются отдельной панелью рядом с окном или у его нижнего края.

| Жест на панели | Результат |
|---|---|
| Перетаскивание правой кнопкой мыши | Свободное положение |
| `Shift` при перетаскивании | Привязка к ближайшему внутреннему краю |
| `Ctrl` при перетаскивании | Привязка к ближайшему внешнему краю |
| `Ctrl+Shift+ПКМ` | Вернуть автоматическое размещение |

Положение сохраняется между запусками по пути к приложению и классу окна.
Заголовок не учитывается: все окна одного класса в том же приложении
используют общую настройку. Панель следует за окном при перемещении и смене
масштаба. Если у выбранного внешнего края нет места, панель временно занимает
запасную позицию и возвращается к краю, когда место появляется.

## Издания и поддержка

- **Community** — бесплатная сборка под GNU GPL v2. Лицензия разрешает
  использование в любых целях, включая коммерческие; поддержка — через
  GitHub Issues и Discussions без гарантированного времени ответа.
- **Pro Support** — годовая подписка на поддержку для организаций: SLA,
  приоритетные исправления, security-фиксы, артефакты для развёртывания и
  закрывающие документы. Это договор на услуги; само ПО остаётся под GPLv2,
  а исправления попадают в публичные релизы.

Условия, SLA и тарифы: [docs/commercial.md](docs/commercial.md)
(EN: [docs/commercial.en.md](docs/commercial.en.md)).
Порядок обращения: [SUPPORT.md](SUPPORT.md). Донаты приветствуются.

## Code signing policy

Подпись релизов приостановлена по решению от 23.11.2026.
[CODE_SIGNING.md](CODE_SIGNING.md) описывает требования к будущей подписи:
сборка только в GitHub Actions, ручное одобрение, deep signing MSI и проверка
`signtool`. Если проект вернётся к вопросу, основной путь — повторная заявка
в SignPath Foundation после роста публичной известности; коммерческие CA
недоступны для региона. После включения подписи раздел будет обновлён.
Технические детали: [docs/signing.md](docs/signing.md).

## Требования для сборки

- Windows 11 x64;
- .NET SDK 10.0.400+;
- Visual Studio 2022/2026 с workload «Desktop development with C++» и
  Windows 11 SDK 10.0.26100;
- CMake 3.28+ (для нативной библиотеки);
- WiX Toolset 6 восстанавливается как NuGet-пакет.

## Сборка

```powershell
dotnet build DxTools.sln -c Release
dotnet test DxTools.sln -c Release
powershell -ExecutionPolicy Bypass -File build/build.ps1 -Configuration Release
```

Результат: `artifacts/publish/` (self-contained приложение) и
`artifacts/DxTools-1.0.5-x64.msi`.

Локальная сборка нативной библиотеки без MSVC возможна через portable Zig
(см. `build/build.ps1`), но эталонной считается сборка MSVC в CI.

## Структура

```
src/DxTools.App        WPF UI, трей, настройки
src/DxTools.Core       домен, настройки, утилиты
src/DxTools.Engine     фоновые сервисы
src/DxTools.Interop    P/Invoke и загрузка native DLL
native/                C++ библиотека
tests/                 unit-тесты
installer/             WiX 6 MSI
build/                 сборочные скрипты
```

## Документация

- [spec.md](spec.md) — спецификация и план;
- [docs/reports/phase-0.md](docs/reports/phase-0.md) — отчёт Phase 0;
- [docs/reports/phase-1.md](docs/reports/phase-1.md) — отчёт Phase 1;
- [docs/reports/phase-2.md](docs/reports/phase-2.md) — отчёт Phase 2;
- [docs/reports/phase-2b.md](docs/reports/phase-2b.md) — отчёт Phase 2B;
- [docs/reports/phase-2c.md](docs/reports/phase-2c.md) — отчёт Phase 2C;
- [docs/reports/phase-2d.md](docs/reports/phase-2d.md) — отчёт Phase 2D;
- [docs/reports/phase-2e.md](docs/reports/phase-2e.md) — отчёт Phase 2E;
- [docs/reports/phase-2f.md](docs/reports/phase-2f.md) — отчёт Phase 2F;
- [docs/reports/phase-2g.md](docs/reports/phase-2g.md) — отчёт Phase 2G;
- [docs/reports/phase-2h.md](docs/reports/phase-2h.md) — отчёт Phase 2H;
- [docs/reports/phase-2i.md](docs/reports/phase-2i.md) — отчёт Phase 2I;
- [docs/reports/phase-2j.md](docs/reports/phase-2j.md) — отчёт Phase 2J;
- [docs/reports/phase-2k.md](docs/reports/phase-2k.md) — отчёт Phase 2K;
- [docs/reports/phase-3a.md](docs/reports/phase-3a.md) — отчёт Phase 3A;
- [docs/reports/phase-3b.md](docs/reports/phase-3b.md) — отчёт Phase 3B;
- [docs/reports/phase-3c.md](docs/reports/phase-3c.md) — отчёт Phase 3C;
- [docs/reports/phase-3d.md](docs/reports/phase-3d.md) — отчёт Phase 3D;
- [docs/reports/rc-1.0.0-rc.8.md](docs/reports/rc-1.0.0-rc.8.md) — отчёт RC 1.0.0-rc.8;
- [docs/reports/rc-1.0.0-rc.7.md](docs/reports/rc-1.0.0-rc.7.md) — отчёт RC 1.0.0-rc.7;
- [docs/reports/rc-1.0.0-rc.6.md](docs/reports/rc-1.0.0-rc.6.md) — отчёт RC 1.0.0-rc.6;
- [docs/reports/rc-1.0.0-rc.5.md](docs/reports/rc-1.0.0-rc.5.md) — отчёт RC 1.0.0-rc.5;
- [docs/reports/rc-1.0.0-rc.4.md](docs/reports/rc-1.0.0-rc.4.md) — отчёт RC 1.0.0-rc.4;
- [docs/reports/rc-1.0.0-rc.3.md](docs/reports/rc-1.0.0-rc.3.md) — отчёт RC 1.0.0-rc.3;
- [docs/reports/rc-1.0.0-rc.2.md](docs/reports/rc-1.0.0-rc.2.md) — отчёт RC 1.0.0-rc.2;
- [docs/reports/rc-1.0.0.md](docs/reports/rc-1.0.0.md) — отчёт RC 1.0.0-rc.1;
- [USER_MANUAL.md](USER_MANUAL.md) — руководство пользователя;
- [SECURITY.md](SECURITY.md) — политика безопасности;
- [SUPPORT.md](SUPPORT.md) — порядок получения поддержки;
- [CONTRIBUTING.md](CONTRIBUTING.md) — правила участия;
- [CODE_SIGNING.md](CODE_SIGNING.md) — политика подписи кода;
- [TRADEMARK.md](TRADEMARK.md) — политика использования бренда;
- [docs/security-review.md](docs/security-review.md) — security review;
- [docs/release-checklist.md](docs/release-checklist.md) — release checklist;
- [docs/commercial.md](docs/commercial.md) — издания и коммерческая поддержка;
- [docs/commercial.en.md](docs/commercial.en.md) — editions and commercial
  support (EN);
- [docs/arm64.md](docs/arm64.md) — ARM64 build;
- [docs/signing.md](docs/signing.md) — подпись и UIAccess;
- [CHANGELOG.md](CHANGELOG.md) — история версий;
- [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) — сторонние компоненты.

## Участие

Проект распространяется по GPLv2. Отправляя изменения, вы соглашаетесь
лицензировать их на тех же условиях. Не добавляйте код и ресурсы,
несовместимые с GPLv2, и не добавляйте в код проверки лицензий или DRM:
коммерческая модель построена на поддержке, а не на ограничениях.
Подробности — в [CONTRIBUTING.md](CONTRIBUTING.md).

## Лицензия

Copyright (C) 2026 DxTools contributors.

Код распространяется по GNU GPL v2 (`GPL-2.0-only`): программу можно
использовать, изменять и распространять в любых целях, включая коммерческие.
Коммерческая поддержка (Pro Support) — отдельный договор на услуги и не
ограничивает права, предоставленные GPL.

Программа распространяется в надежде, что она будет полезной, но БЕЗ
КАКИХ-ЛИБО ГАРАНТИЙ. Полный текст — в [LICENSE](LICENSE).
