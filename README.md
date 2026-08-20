# AORUS Control

Персональное приложение для AORUS 15X ASF: повседневное управление без запуска `GCC.exe`.

## Скриншоты

![Главное окно](screenshots/main.png)

![Редактор кривой вентиляторов](screenshots/fan-curve.png)

## Что умеет

- вентиляторы Normal, Gaming, Quiet, Turbo и до 6 своих кривых;
- белая подсветка клавиатуры и задней панели, программное автоотключение через 60 с;
- зарядка 100 / 80 / 60 %;
- планы Windows: Экономия, Баланс, Высокая, Максимум;
- NVIDIA Dynamic Boost (сначала вентилятор);
- восстановление после входа, сна и смены питания;
- автозапуск из окна настроек;
- приложение может запускать ThrottleStop при старте (путь в ⚙; в автозагрузку Windows ThrottleStop само не пишется).

Не входит: профили GCC / CPUOC, power overlay, RGB, цветовые профили дисплея.

GCC остаётся установленным ради драйверов, WMI и `CPUOC.dll`. `GCC.exe` и OpenRGB не должны работать одновременно с этим приложением.

## Сборка

Visual Studio 2022 Build Tools и .NET Framework 4.8 Targeting Pack.

```powershell
& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe" AorusControl.sln /m /p:Configuration=Debug /p:Platform=x64
& ".\tests\AorusControl.Tests\bin\x64\Debug\AorusControl.Tests.exe"
```

```powershell
& ".\src\AorusControl\bin\x64\Debug\AorusControl.exe" --dry-run
& ".\src\AorusControl\bin\x64\Debug\AorusControl.exe" --diagnose
```

## CI / релиз

Push и pull request собирают Release x64 и гоняют тесты.

Создайте GitHub Release (tag) — в Assets появится `AorusControl.exe`.

Нужен Windows x64 с .NET Framework 4.8; exe с `requireAdministrator`.

Обычные тесты не пишут в оборудование. Живая запись — только allowlisted `--canary` после явного согласия.

**Только AORUS 15X ASF.** Не запускайте `--canary`, если не понимаете, что команда пишет в оборудование. Пока это приложение работает, держите `GCC.exe` и OpenRGB закрытыми.

Лицензия MIT (`LICENSE`).
