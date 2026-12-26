# TrayCharge

A Windows 11 taskbar widget that shows the battery level of your mouse, keyboard, headphones and other wireless devices.

## Features

- A strip on the taskbar with an icon and a percentage for each connected device. Drag it along the taskbar to move it.
- Status marks inside the icon: a bolt while charging, and "Zz" while the device sleeps (the last known level is shown).
- A WinUI 3 style menu on left or right click: choose devices, polling interval, low battery notifications and start with Windows.
- Dark and light themes.

The interface is in Ukrainian.

## Supported devices

| Device | Where the level comes from |
| --- | --- |
| Bluetooth | The standard Battery Service, or the level Windows keeps for the device |
| MCHOSE mice on a 2.4 GHz receiver (VID `3837`) | Feature report `0x11`, command `0x06` |
| Keyboards on a Compx receiver (`3554:FA09`) | Report `0x13`, command `0x4A` |

Tested with an MCHOSE A7 V2 Ultra+ mouse and a keyboard on the `3554:FA09` receiver. A keyboard on a cable does not report its real level, so the widget shows the last known one.

## Build

You need Windows 11 and the .NET 10 SDK.

```powershell
dotnet publish -c Release -o out
```

The result is `out\TrayCharge.exe`. Running it requires the .NET 10 Desktop Runtime. Settings are stored in `settings.json` next to the program.

## Diagnostics

- `TrayCharge.exe --dump file.txt` writes the raw device replies.
- `TrayCharge.exe --preview file.png` renders the widget with sample data.

## Credits

These projects helped me understand the receiver protocols: [MCHOSE-A7V2UltraPlus-Battery](https://github.com/ackd7/MCHOSE-A7V2UltraPlus-Battery), [MchoseBatteryTray](https://github.com/HifumiDaisuki01/MchoseBatteryTray), [mchose-linux](https://github.com/icepie/mchose-linux), [peripheral-battery-monitor](https://github.com/Brien26/peripheral-battery-monitor) and [Wireless-Device-Battery-Monitor](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor).
