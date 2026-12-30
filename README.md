# ChargeWidget

A Windows 11 taskbar widget that shows the battery level of your mouse, keyboard, headphones and other wireless devices.

## Features

- A strip on the taskbar with an icon and a percentage for each connected device. Drag it along the taskbar to move it.
- Galaxy Buds: the level of each earbud and of the case, in the **Devices** menu.
- Status marks inside the icon: a bolt while charging, and "Zz" while the device sleeps (the last known level is shown).
- A WinUI 3 style menu on left or right click: choose devices, polling interval, low battery notifications and start with Windows.
- Dark and light themes.
- Installs new versions by itself. You can turn this off in the **App updates** menu.

The interface is in English and Ukrainian. It follows the language of Windows until you choose one in the menu.

## Install

1. Download `ChargeWidget.exe` from the [latest release](https://github.com/Lycuferchuk/ChargeWidget/releases/latest).
2. Put it in a folder of its own that you can write to, because the settings are saved next to it.
3. Run it. If Windows asks for the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (x64), install it first.

The program is not signed, so Windows may show a SmartScreen warning.

## Updates

Shortly after it starts and then every six hours, the program asks GitHub for the latest release. A newer one is downloaded, compared with the SHA-256 checksum that GitHub reports, started once as a test, and put in place of the old file. The widget then restarts and shows a notification. Your settings stay.

Version 1.0.0 has no updater, so download the next version by hand once.

## Supported devices

| Device | Where the level comes from | Tested |
| --- | --- | --- |
| Bluetooth | The standard Battery Service, or the level Windows keeps for the device | No |
| Samsung Galaxy Buds | Samsung's serial channel over Bluetooth, status message `0x61` | Buds2 Pro |
| MCHOSE mice, 2.4 GHz (VID `3837`) | Feature report `0x11`, command `0x06` | A7 V2 Ultra+ |
| Keyboards on the Compx receiver `3554:FA09` (AULA, MCHOSE and others) | Report `0x13`, command `0x4A` | One keyboard |
| Mice on Compx receivers (VID `3554`, `373B`, `3710`, `3770`, `33E4`, `3662`) | Report `0x08`, command `0x04` | No |
| Logitech on Unifying, Bolt and Lightspeed receivers or a cable | HID++ 2.0 features `0x1004`, `0x1000` and `0x1001` | No |
| Razer mice (VID `1532`) | Command class `0x07`, commands `0x80` and `0x84` | No |
| Wireless gamepads | The battery report from Windows | No |

"No" means the reader follows a description of the protocol but has not been tried on a real device. If yours shows a wrong level or does not appear, open an issue and attach the output of `--dump`.

Only battery and device information is requested; no device settings are changed. A keyboard on a cable does not report its real level, so the widget shows the last known one. For Logitech devices that report only a voltage, the percentage is an estimate.

## Build

You need Windows 11 and the .NET 10 SDK.

```powershell
dotnet publish -c Release -o out
```

The result is `out\ChargeWidget.exe`. Running it requires the .NET 10 Desktop Runtime. Settings are stored in `settings.json` next to the program.

To run the tests of the device reply parsers:

```powershell
dotnet test Tests
```

To check a real update from one version to the next, on Windows:

```powershell
./Tests/update.ps1
```

### Releases

Every merge to `main` that changes the program is published as a release by the [Build](.github/workflows/build.yml) workflow, with the last number of the version one higher. For a new major or minor version, change `Version` in `ChargeWidget.csproj`. Local builds do not update themselves.

## Source layout

| Folder | Contents |
| --- | --- |
| `App` | Start-up, the main window that ties everything together, settings, languages and updates |
| `Devices` | One reader per protocol, and access to HID devices |
| `Taskbar` | The strip on the taskbar and the tray icon |
| `Interface` | The menu, its window, colors and fonts |
| `Assets` | The program icon and manifest |
| `Tests` | Tests of the device reply parsers, on synthetic packets, and of the updater |

## Diagnostics

- `ChargeWidget.exe --dump file.txt` writes the raw device replies.
- `ChargeWidget.exe --preview file.png` renders the widget with sample data.

## Credits

These projects helped me understand the device protocols: [MCHOSE-A7V2UltraPlus-Battery](https://github.com/ackd7/MCHOSE-A7V2UltraPlus-Battery), [MchoseBatteryTray](https://github.com/HifumiDaisuki01/MchoseBatteryTray), [mchose-linux](https://github.com/icepie/mchose-linux), [peripheral-battery-monitor](https://github.com/Brien26/peripheral-battery-monitor), [Wireless-Device-Battery-Monitor](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor), [GalaxyBudsClient](https://github.com/timschneeb/GalaxyBudsClient), [OpenRazer](https://github.com/openrazer/openrazer) and the Linux [hid-logitech-hidpp](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-logitech-hidpp.c) driver.

## License

[MIT](LICENSE)
