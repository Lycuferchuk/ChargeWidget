# TrayCharge

Віджет для панелі завдань Windows 11, який показує заряд миші, клавіатури, навушників та інших бездротових пристроїв.

## Можливості

- Смужка на панелі завдань: іконка й відсоток для кожного під'єднаного пристрою. Її можна перетягувати вздовж панелі.
- Позначки в самій іконці: блискавка під час зарядки, «Zz», коли пристрій спить (тоді показано останній відомий заряд).
- Меню в стилі WinUI 3 на лівий або правий клік: вибір пристроїв, частота оновлення, сповіщення про низький заряд, запуск з Windows.
- Темна й світла теми.

## Які пристрої підтримуються

| Пристрій | Звідки береться заряд |
| --- | --- |
| Bluetooth | стандартна служба Battery Service або рівень, який зберігає сама Windows |
| Миші MCHOSE, приймач 2.4 ГГц (VID `3837`) | feature report `0x11`, команда `0x06` |
| Клавіатури на приймачі Compx (`3554:FA09`) | report `0x13`, команда `0x4A` |

Перевірено на миші MCHOSE A7 V2 Ultra+ і клавіатурі з приймачем `3554:FA09`. Під'єднана кабелем клавіатура не повідомляє справжнього рівня, тому віджет показує останній відомий.

## Збірка

Потрібні Windows 11 і .NET 10 SDK.

```powershell
dotnet publish -c Release -o out
```

Готова програма: `out\TrayCharge.exe`. Для запуску потрібен .NET 10 Desktop Runtime. Налаштування зберігаються у `settings.json` поруч із програмою.

## Діагностика

- `TrayCharge.exe --dump файл.txt` записує сирі відповіді пристроїв.
- `TrayCharge.exe --preview файл.png` малює віджет із тестовими даними.

## Подяки

Протоколи приймачів допомогли зрозуміти проєкти [MCHOSE-A7V2UltraPlus-Battery](https://github.com/ackd7/MCHOSE-A7V2UltraPlus-Battery), [MchoseBatteryTray](https://github.com/HifumiDaisuki01/MchoseBatteryTray), [mchose-linux](https://github.com/icepie/mchose-linux), [peripheral-battery-monitor](https://github.com/Brien26/peripheral-battery-monitor) і [Wireless-Device-Battery-Monitor](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor).
