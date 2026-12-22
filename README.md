# Температура ЦП — виджет панели «Виджеты» Windows 11

Нативный мини-виджет для панели «Виджеты» Windows 11 (`Win+W`). Показывает реальную температуру
процессора, нагрузку и максимум за сеанс. Провайдер виджета написан на C# с использованием
`Microsoft.WindowsAppSDK.Widgets` и Adaptive Cards; данные приходят от отдельной службы
`HardwareMonitorService` (см. `..\Service`), которая читает датчики через
[LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 0.9.6.

![Виджет «Температура ЦП», размер Medium](docs/widget-medium.png)

| Small | Large |
| --- | --- |
| ![Small](docs/widget-small.png) | ![Large](docs/widget-large.png) |

## Возможности

- Настоящий виджет панели «Виджеты» (не отдельное окно): открывается по `Win+W`, закрепляется через
  «+» → «Температура ЦП» → «Добавить мини-приложение».
- Три размера карточки — Small, Medium и Large; переключение через меню `…` на карточке.
- Обновление раз в секунду: температура, нагрузка, максимум с момента запуска службы, выбранный
  датчик, модель процессора и время обновления.
- Цветовая индикация и статус: `НОРМА` (до 65 °C, зелёный), `ТЕПЛО` (65–79 °C, жёлтый),
  `ГОРЯЧО` (80–89 °C, оранжевый), `КРИТИЧНО` (от 90 °C, красный).
- Понятные карточки состояния: служба не запущена, нет связи, подключение, не хватает прав,
  не установлен PawnIO, датчик недоступен, процессор не найден.
- Автоматическое переподключение к службе каждые 2 секунды; служба работает в фоне и переживает
  перезагрузку.
- Светлая и тёмная темы оформления применяются хостом панели «Виджеты».

## Архитектура

```text
HardwareMonitor/                      (корень репозитория)
├─ Service/                           общая служба мониторинга оборудования
│  └─ HardwareMonitorService          Windows-служба (LocalSystem, автозапуск)
│       └─ LibreHardwareMonitor 0.9.6 → PawnIO → CPU, Super I/O, NVMe, память, GPU, сеть…
└─ CPUtemperature/                    этот виджет
   └─ CPUtemperature.WidgetProvider   MSIX, COM ExeServer, без прав администратора
        │ named pipe \\.\pipe\HardwareMonitorService.Telemetry.v1 (построчный JSON)
        └─ HardwareMonitorService     клиент канала и источник данных виджета
```

- **HardwareMonitorService** (папка `..\Service`) — общая служба мониторинга. Устанавливается в
  `C:\Program Files\HardwareMonitorService\HardwareMonitorService.exe`, работает от `LocalSystem`
  и публикует снимки телеметрии в именованный канал.
  Служба поддерживает все группы LHM (CPU, материнская плата/Super I/O, память, GPU, накопители,
  сеть, батарея, БП, мониторы питания), но открывает и опрашивает только те группы, которые нужны
  активным подпискам клиентов. Виджет температуры CPU подписан на пресет
  `TelemetrySubscription.CpuWidget` (`sensorTypes: ["Fan"]`), поэтому служба держит открытыми
  только группы `Cpu`, `Motherboard` и `Controller`, а виджет получает около 1,1 КБ JSON вместо
  ~93 КБ; другие виджеты смогут передавать свои `sensorTypes`/`hardwareTypes`, и служба добавит
  нужные группы (например, `Storage` для виджета дисков). Канал разрешает `Authenticated Users`
  чтение и запись, чтобы виджет без прав администратора мог подключиться и отправить подписку.
- **HardwareMonitorService.Core** (`..\Service\src\HardwareMonitorService.Core`) — общие модели
  телеметрии, выбор датчиков CPU, протокол, JSON-сериализация, pipe-клиент.
- **CPUtemperature.WidgetCore** — сборка Adaptive Card и шаблоны карточек для трёх размеров,
  пороги температур.
- **CPUtemperature.WidgetProvider** — COM-сервер виджета (`IWidgetProvider`), упакованный в MSIX.
  Запускается хостом панели «Виджеты» без повышения прав, подключается к службе, получает снимки и
  обновляет карточки. Поддерживает восстановление закреплённых виджетов и завершается после удаления
  последнего виджета.
- **packaging** — манифест пакета, значки, иконка и скриншот для панели «Виджеты».
- **scripts** (`CPUtemperature\scripts`) — упаковка MSIX и установка/удаление виджета; скрипты
  самой службы лежат в `..\Service\scripts`.

Служба нужна потому, что хост панели «Виджеты» и провайдер работают без прав администратора, а
LibreHardwareMonitor 0.9.6 читает MSR/SMU, Super I/O и SMART только через привилегированный
драйвер PawnIO.

## Данные службы

`HardwareMonitorService` умеет открывать в LHM все группы: CPU, материнская плата (Super I/O, EC),
память, GPU (AMD/NVIDIA/Intel), накопители и контроллеры, сеть, батарея, PSU, мониторы питания.
Открываются только группы, нужные активным подпискам (см. `Service\README.md`), а команда
`--probe` и подписка `Full` открывают всё. Каждый датчик с числовым значением попадает в массив
`sensors` снимка:

```json
{
  "hardwareType": "SuperIO",
  "hardwareName": "ITE IT8689E",
  "hardwareIdentifier": "/lpc/it8689e/0",
  "parentHardwareType": "Motherboard",
  "parentHardwareName": "Gigabyte B550M DS3H AC",
  "sensorType": "Fan",
  "name": "CPU Fan",
  "index": 0,
  "value": 765.3062
}
```

Верхнеуровневые поля `temperatureC`, `loadPercent`, `maxTemperatureC`, `cpuName`, `sensorName`
содержат сводку по CPU. Поле `temperatureHistory` — история температуры CPU (до 60 последних
значений, обновляется раз в секунду), используется для графика в Medium-карточке. Поле `sensors`
используется для выбора оборотов вентилятора CPU (`CpuFanSelector`); виджет запрашивает только
датчики типа `Fan`, а полный список датчиков получают диагностические клиенты (`--probe`,
`--self-test`) и будущие виджеты со своими подписками.

Пример данных на этом ПК (Gigabyte B550M DS3H AC, Ryzen 7 5700G):

- вентиляторы Super I/O: `CPU Fan` ≈ 765 об/мин; `System Fan #1/#2` = 0;
- напряжения Super I/O: `Vcore` 1.38 В, `+12V` 12.31 В, `+5V` 5.07 В, `+3.3V` 3.35 В,
  `+3V Standby` 3.29 В, `CMOS Battery` 3.17 В, `DIMM` 1.37 В, `Vcore SoC` 1.0 В, `VDDP` 0.9 В;
- температуры NVMe: Samsung 980 PRO — 48 °C (Composite), Samsung 970 EVO Plus — 53 °C (Composite);
- температуры Super I/O: System 39 °C, Chipset 59 °C, VRM MOS 62 °C, CPU 64 °C;
- всего датчиков: 443 (CPU 65, память 78, сеть 217, накопители 42, Super I/O 17, графика 24).

Подробнее о службе, протоколе и режиме `--probe` — в [`..\Service\README.md`](../Service/README.md).

## Требования

- Windows 11 x64 с панелью «Виджеты» (в манифесте указан минимум `10.0.22000.0`).
- Драйвер [PawnIO](https://pawnio.eu/) — без него часть датчиков службы будет недоступна.
- Права администратора для установки и удаления (служба, сертификат, MSIX).
- .NET 10 Runtime для работы провайдера (в репозитории он публикуется framework-dependent; служба
  публикуется self-contained).
- Для сборки из исходников: .NET SDK 10 и WinApp CLI (`winget install Microsoft.WinAppCli`).

## Сборка и упаковка

Команды из корня `CPUtemperature`:

```powershell
# Тесты виджета
dotnet test .\CPUtemperature.sln -c Release

# Тесты службы
dotnet test ..\Service\HardwareMonitorService.sln -c Release

# Публикация службы в ..\Service\dist\HardwareMonitorService.exe
powershell -NoProfile -ExecutionPolicy Bypass -File ..\Service\scripts\publish.ps1

# Публикация провайдера, службы, сертификат и MSIX
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1
```

`package.ps1` вызывает `..\Service\scripts\publish.ps1`, публикует провайдер, генерирует
dev-сертификат (если его ещё нет), собирает и подписывает MSIX. Результат в `dist\`:

| Файл | Назначение |
| --- | --- |
| `CPUtemperatureWidget.msix` | Пакет виджета для установки |
| `HardwareMonitorService.exe` | Self-contained single-file копия службы |
| `CPUtemperatureWidget.pfx` | Самоподписанный dev-сертификат (пароль `password`) |
| `CPUtemperatureWidget.cer` | Открытая часть сертификата для `LocalMachine\TrustedPeople` |

Параметры `package.ps1`: `-Configuration` (по умолчанию `Release`), `-Runtime` (`win-x64`),
`-SkipCertificate` (не генерировать сертификат, если он уже есть). Сертификат создаётся через
`winapp cert generate` и подходит только для локальной разработки и тестирования — для публикации
в Store или распространения нужен доверенный сертификат подписи кода.

## Установка

1. Откройте PowerShell **от имени администратора** в корне `CPUtemperature` и выполните:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\install.ps1
   ```

   Скрипт удаляет предыдущую версию пакета, вызывает
   `..\Service\scripts\install-service.ps1` (переустанавливает службу `HardwareMonitorService` в
   `C:\Program Files\HardwareMonitorService`), импортирует `CPUtemperatureWidget.cer` в
   `LocalMachine\TrustedPeople` и устанавливает `CPUtemperatureWidget.msix`.

2. Нажмите `Win+W`, нажмите «+», выберите «Температура ЦП» и нажмите «Добавить мини-приложение».
   Виджет появится на панели «Виджеты».

При переустановке пакета закреплённый виджет может исчезнуть — закрепите его снова через «+».

Обновить только пакет виджета без прав администратора (если служба и сертификат уже установлены):

```powershell
Get-AppxPackage -Name CPUtemperatureWidget | Remove-AppxPackage
Add-AppxPackage .\dist\CPUtemperatureWidget.msix -ForceApplicationShutdown
```

Обновить только службу (PowerShell от имени администратора, после `publish.ps1`):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ..\Service\scripts\install-service.ps1
```

## Использование

- `Win+W` — открыть панель «Виджеты».
- Меню `…` на карточке — выбрать размер `Small` / `Medium` / `Large`, переместить или удалить виджет.
- **Small**: график температуры на всю высоту виджета в качестве фона, поверх него — температура
  в верхнем левом углу и значок вентилятора с оборотами CPU в верхнем правом.
- **Medium**: название процессора и время обновления со значком в шапке, блок по всей ширине с
  графиком температуры за последнюю минуту и температурой в верхнем левом углу, ниже —
  «Нагрузка: N%» слева и значок вентилятора с оборотами CPU справа. График и температура раскрашены
  по значению: ниже 65 °C — зелёный, 65–80 °C — жёлтый, 80–90 °C — оранжевый, выше 90 °C — красный
  (с плавными переходами у порогов). Над линиями сетки справа подписана шкала: максимальное
  значение, два промежуточных и минимальное.
- **Large**: название процессора, крупная температура, график температуры за минуту во всю ширину
  с подписями шкалы, компактная шкала температур с выделением текущего диапазона, плитки нагрузки,
  максимума, оборотов вентилятора и времени обновления, а также строка с датчиком.

## Удаление

В PowerShell от имени администратора:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\uninstall.ps1
```

Скрипт удаляет пакет и виджет, вызывает `..\Service\scripts\uninstall-service.ps1` (останавливает и
удаляет службу `HardwareMonitorService` и её каталог в `Program Files`), очищает сертификаты
`CN=CPUTemperatureWidget` из `LocalMachine\TrustedPeople` и `CurrentUser\My` (пока сертификат не
импортирован из CER-файла в `dist`). Параметры: `-KeepCertificate` — не удалять сертификаты,
`-RemoveLogs` — удалить каталоги журналов.

## Журналы и диагностика

- `C:\ProgramData\HardwareMonitorService\logs\service.log` — журнал службы (при превышении 512 КБ
  ротируется в `service.log.old`).
- `%LOCALAPPDATA%\CPUTemperatureWidget\provider.log` — журнал провайдера (аналогичная ротация в
  `provider.log.old`).

Проверить состояние службы и пакета:

```powershell
Get-Service HardwareMonitorService
Get-AppxPackage -Name CPUtemperatureWidget | Select-Object Name, Version, Status
```

Диагностика службы и списка датчиков (для полного набора нужны права администратора):

```powershell
# Из терминала от имени администратора
..\Service\dist\HardwareMonitorService.exe --probe --wait 20 --output "$env:TEMP\hardwaremonitor-probe.json"
Get-Content "$env:TEMP\hardwaremonitor-probe.json" -Encoding UTF8
```

Самопроверка провайдера без прав администратора (подключается к службе по pipe, получает снимок и
строит данные карточки):

```powershell
$exe = Join-Path (Get-AppxPackage -Name CPUtemperatureWidget).InstallLocation 'CPUtemperature.WidgetProvider.exe'
& $exe --self-test --output "$env:TEMP\cputemperature-selftest.json" --wait 25 | Out-Host
Get-Content "$env:TEMP\cputemperature-selftest.json" -Encoding UTF8
```

В JSON будут поля `connected`, `snapshot` (статус, температура, нагрузка, датчик, процессор и массив
`sensors` со всеми датчиками службы) и `data` (подставленные значения Adaptive Card). Параметр
`--wait` задаёт время ожидания в секундах (по умолчанию 4; при первом открытии LHM службе нужно
около 10–12 секунд, поэтому лучше указывать `25`), `--output` — путь к файлу результата (по
умолчанию `%TEMP%\cputemperature-selftest.json`).

Консольные режимы службы (на время запуска остановите установленную службу, так как используется
то же имя канала `HardwareMonitorService.Telemetry.v1`):

```powershell
# Демо-данные без доступа к датчикам; можно запускать без прав администратора
..\Service\dist\HardwareMonitorService.exe --demo

# Реальные датчики; терминал должен быть запущен от имени администратора
..\Service\dist\HardwareMonitorService.exe --console
```

## Датчики и пороги

- Карточка виджета использует выбранный датчик температуры CPU и нагрузку CPU из снимка службы.
  Приоритет датчиков температуры: `Core (Tctl/Tdie)` → `CPU Package` → `Core Max` →
  `Core Average` → `Tdie` → `Tctl`/`Package` → отдельные ядра → прочие датчики CPU. Служебные
  `Distance to TjMax`, `*Critical*`, `*Warning*`, `*Trip*` игнорируются.
- Приоритет датчиков нагрузки: `CPU Total` → `Total` → `CPU Core Average` → `Core Max` → прочие
  датчики нагрузки CPU; значение ограничивается диапазоном 0–100 %.
- Достоверная температура — от 1 до 150 °C; при равном приоритете выбирается более горячий датчик.
- Если показание пропадает, служба до 3 секунд удерживает последнее значение, затем публикует
  статус «Датчик температуры недоступен» и продолжает опрос. При ошибке монитора опрос
  повторяется через 5 секунд.
- Максимум за сеанс накапливается в службе с момента её запуска (не с момента открытия панели).
- Все остальные датчики (вентиляторы, напряжения, температуры дисков, память, сеть и т.д.) служба
  передаёт в поле `sensors`, не влияя на текущую карточку температуры CPU.

| Температура | Статус | Цвет |
| --- | --- | --- |
| < 65 °C | НОРМА | зелёный `#2DA44E` (`good`) |
| 65–79.9 °C | ТЕПЛО | жёлтый `#E0A100` (`warning`) |
| 80–89.9 °C | ГОРЯЧО | оранжевый `#E67E22` |
| ≥ 90 °C | КРИТИЧНО | красный `#D93025` (`attention`) |

Тексты температуры и статуса с собственными цветами, а также сам график со шкалой рисуются в
PNG-картинки (data URI) через `WidgetTextImage` и `TemperatureChartImage`, так как Adaptive Cards
поддерживает только фиксированный набор цветов (`good`, `warning`, `attention`) без оранжевого, а
встроенный SVG-рендерер хоста не отрисовывает текст. Для `System.Drawing.Common` проект
`CPUtemperature.WidgetCore` нацелен на `net10.0-windows`.

## Структура проекта

```text
HardwareMonitor/
├─ Service/                              # общая служба (см. Service/README.md)
│  ├─ HardwareMonitorService.sln
│  ├─ src/HardwareMonitorService.Core/   # модели, протокол, pipe-клиент, выбор датчиков CPU
│  ├─ src/HardwareMonitorService/        # Windows-служба, LHM-источник, pipe-сервер, --probe
│  ├─ tests/HardwareMonitorService.Tests/
│  └─ scripts/                           # publish.ps1, install-service.ps1, uninstall-service.ps1
└─ CPUtemperature/                       # виджет
   ├─ CPUtemperature.sln
   ├─ README.md
   ├─ .gitignore
   ├─ packaging/
   │  ├─ Package.appxmanifest            # identity, COM ExeServer, WidgetProvider app extension
   │  ├─ Assets/                         # логотипы пакета
   │  └─ ProviderAssets/                 # иконка и скриншот виджета для панели «Виджеты»
   ├─ scripts/
   │  ├─ package.ps1                     # провайдер + служба + сертификат + MSIX
   │  ├─ install.ps1                     # служба, сертификат и MSIX (нужны права администратора)
   │  └─ uninstall.ps1                   # удаление виджета и службы (нужны права администратора)
   ├─ src/
   │  ├─ CPUtemperature.WidgetCore/      # AdaptiveCardBuilder, шаблоны, TemperatureScale
   │  └─ CPUtemperature.WidgetProvider/  # COM-сервер IWidgetProvider, SelfTest
   ├─ tests/CPUtemperature.Tests/        # 43 теста карточек, графика и порогов
   ├─ docs/                              # реальные скриншоты виджета (Small, Medium, Large)
   └─ dist/                              # результаты scripts\package.ps1
```

## Устранение неполадок

| Симптом | Причина и решение |
| --- | --- |
| Виджета нет в списке «+» | Проверьте `Get-AppxPackage -Name CPUtemperatureWidget`. Если пакет установлен, закройте и снова откройте панель `Win+W`; при необходимости переустановите пакет. |
| «Нет связи со службой» или «Служба мониторинга не запущена» | Проверьте `Get-Service HardwareMonitorService`; запустите службу (`Start-Service HardwareMonitorService` в PowerShell администратора) и смотрите `C:\ProgramData\HardwareMonitorService\logs\service.log`. |
| «Нужен драйвер PawnIO» | Установите PawnIO с [pawnio.eu](https://pawnio.eu/) и перезапустите службу (`Restart-Service HardwareMonitorService`). |
| «Нужны права администратора» | Служба запущена не от `LocalSystem`; переустановите её через `install-service.ps1` или `scripts\install.ps1`. |
| «Датчик температуры недоступен» или «Процессор не найден» | Проверьте `service.log`; в виртуальных машинах и на части оборудования датчик может отсутствовать. |
| Карточка долго показывает «Подключение к службе…» | Служба открывает нужные группы LHM (для виджета ЦП — `Cpu`, `Motherboard`, `Controller`) после подключения виджета; это может занять несколько секунд. Если дольше — проверьте `service.log`. |
| Виджет пропал после обновления пакета | Переустановка пакета или смена имени канала сбрасывает соединение; закрепите виджет снова через «+». |
| Ошибка MSIX `0x80073CFB` | Установлена та же версия пакета с другим содержимым: удалите старый пакет (`Get-AppxPackage -Name CPUtemperatureWidget \| Remove-AppxPackage`) или запустите `install.ps1`. |
| Ошибка сертификата `0x800B0109` | Сертификат не доверен: импортируйте `dist\CPUtemperatureWidget.cer` в `LocalMachine\TrustedPeople` или запустите `install.ps1` от имени администратора. |
| PowerShell не запускает скрипты | Запускайте через `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\<script>.ps1` или из PowerShell с политикой, разрешающей выполнение. |

## Зависимости

- [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 0.9.6 —
  лицензия MPL-2.0 (используется службой `HardwareMonitorService`).
- [PawnIO](https://pawnio.eu/) — подписанный драйвер доступа к MSR/SMU, Super I/O и SMART,
  устанавливается отдельно.
- [Microsoft.WindowsAppSDK.Widgets](https://www.nuget.org/packages/Microsoft.WindowsAppSDK.Widgets)
  2.7.2 — API провайдера виджетов Windows App SDK.
- [WinApp CLI](https://github.com/microsoft/WinAppCli) — упаковка и подпись MSIX.
- [System.Drawing.Common](https://www.nuget.org/packages/System.Drawing.Common) 10.0.0 — отрисовка
  цветных текстовых PNG для карточек.
- .NET 10 и xUnit для сборки и тестов.