# ConsoleRepair Toolkit

[Español](README.md)

Windows app to diagnose and repair consoles. It has three sections:

- **UART reader:** flashes a Raspberry Pi Pico and reads the PS5 error history, the Xbox Series X and Series S boot (POST) codes over I2C, or other devices over 3.3 V UART.
- **HDMI port:** reference readings for PS5, PS4, PS3 and Xbox, and how to build an adapter to measure it.
- **Controller tester:** tests for PlayStation and Xbox controllers, and stick calibration for DualSense and DualShock 4.

The app is available in Spanish and English. It asks for your language the first time, and you can change it with **Idioma / Language**.

![Home screen](docs/inicio-en.png)

> [!WARNING]
> **Beta: not yet tested with a real console.** On a real Raspberry Pi Pico, flashing, switching modes, the self-test and sending and receiving over UART work; reading codes from a console has only passed simulated tests.
> A wiring mistake can damage the console or the Pico. Use it at your own risk, measure before connecting, and do not use it if you have no experience soldering on circuit boards.

## What you need

- 64-bit Windows 10 or 11. Nothing else to install.
- Raspberry Pi Pico, Pico W, Pico 2 or Pico 2 W, and a USB data cable.
- Three wires, a soldering iron and a multimeter.

## Wiring

Every mode uses the same three Pico pins. Choose the mode **before** connecting the wires to the console.

| Pico | PS5 and other devices | Xbox (AARDVARK connector) |
|---|---|---|
| GP0 (pin 1) | RX | SDA, pin 3 |
| GP1 (pin 2) | TX | SCL, pin 1 |
| GND (pin 3) | GND | GND, pin 2 |

- Connect signals and GND only. **Never** connect the Pico's 3V3, VSYS or VBUS to the console.
- 3.3 V signals only. Measure before connecting.
- The points depend on the board (EDM-0xx on PS5). Press **Show the points** to see the photo for your model; [below](#which-ps5-do-i-have) is how to identify it. Zoom with the mouse wheel and drag to move it.
- EDM-051/052: guides disagree on which point is TX and which is RX. If there is no response, swap those two wires.
- There is no PS5 Pro photo because I did not find a reliable source.

## Which PS5 do I have?

The label on the console, on the bottom when it stands upright, has a CFI code. Use it as a guide:

| Label | Console | Likely board |
|---|---|---|
| CFI-10xx | Original | EDM-010 |
| CFI-11xx | Original | EDM-020 |
| CFI-12xx | Original | EDM-030 to 034 |
| CFI-20xx | Slim | EDM-040 or 041 |
| CFI-21xx or later | Slim | Unconfirmed; EDM-051 has been seen in a recent Slim |
| CFI-70xx | Pro | Unconfirmed; there is no photo |

The boards come from parts sellers and forums, not from Sony. Before soldering, find the `EDM-0xx` printed on the board: if it does not match the table, go by the board.

## Usage

1. Download `ConsoleRepairToolkit.exe` from the [latest release](https://github.com/NosabeYT1/ConsoleRepair-Toolkit/releases), put it anywhere you like and open it. There is nothing to install. Your language and its downloads (photos, codes and MicroPython) are stored in `%LOCALAPPDATA%\ConsoleRepairToolkit`; if you stop using the app, you can delete that folder. There is also a zip with the program, the licenses and this guide.
   Go to **UART reader** and choose the console.
2. Hold BOOTSEL, plug the Pico in over USB, then release. Press **Flash Pico**.
   The app downloads MicroPython 1.29.0 from micropython.org and checks its SHA-256 hash.
3. Press **Download codes** once to see the descriptions.
4. Read the console:
   - **PS5:** leave it in standby with the power supply plugged in, and press **Read errors**.
   - **Xbox:** turn it on. Codes appear on their own.

To switch consoles, just choose another option; there is no need to flash again. The **← Home** button, at the top left of every section, goes back to the main menu without disconnecting the Pico.

![UART reader](docs/screenshot.png)

### Testing the Pico and the wires

With the Pico connected and **without the console**, join the free ends of the GP0 and GP1 wires and press **Test Pico and wires**. The app says whether everything works or what to check: a loose wire, contact with GND, voltage on the pins or a damaged pin.

If voltage reaches the pins, the Pico sends nothing. The test does not check the GND wire or the solder joints on the console.

If you flashed the Pico with version 1.4, press **Update the Pico** first.

### Checking the HDMI port

> [!CAUTION]
> **NEVER CONNECT IT WHILE THE CONSOLE IS ON!**
> Not for any reason. Turning it off is not enough: unplug it and remove every cable. You can damage the tester and the console.

On the home screen, press **HDMI port**. You do not need the Pico: the app shows the normal diode-mode value of each pin so you can compare it with your tester, and what to check if it reads short, open or different.

![Reference readings for a PS5 HDMI port](docs/hdmi-en.png)

- It follows the order of 24-contact USB-C insertion testers such as the MECHANIC. **Build the adapter** shows how to join an HDMI plug to a USB-C board.
- The values come from the community and from a single console per model. Another tester or multimeter may read somewhat differently: if you can, compare with a working console of the same model.
- The adapter in the diagram has not been tested yet with a real tester and console.
- A port with normal readings can still fail because of the HDMI chip.

### Testing and calibrating controllers

On the home screen, press **Controller tester** and connect the controller. You do not need the Pico.

![Controller tester with sample data](docs/mando-en.png)

| Controller | Tests | Stick calibration |
|---|---|---|
| DualSense, DualShock 4 | Yes, over USB or Bluetooth | Yes, only over USB and on original controllers |
| DualSense Edge | Yes | No |
| Xbox | Yes | With the official [Xbox Accessories](https://www.xbox.com/accessories-app) app, if the model allows it |

- It measures the center (drift), rest noise, circularity, the reach of each side, triggers, buttons and vibration. For PlayStation controllers it also shows reads per second and battery.
- In the drawing, blue is a direction that lands right on the edge, amber one that falls short and violet one that goes past the circle. While calibrating, arrows show where to move the sticks.
- **Vibration:** on the DualSense you choose the type (large or small) and the side (left, right or both), because it has two identical actuators. On the DualShock 4 and Xbox you test the large motor (left), the small one (right) or both: they are different motors and their side cannot be changed. The Xbox trigger motors are not tested.
- Per-side vibration on the DualSense uses the controller's audio output in Windows: if its volume is low, it feels weak.
- On PlayStation controllers, vibration is only tested over USB.
- **Calibrate center** corrects a stick that does not return to the middle. **Calibrate range** teaches the controller how far it reaches.
- The calibration is temporary until you press **Save to controller**, which replaces the previous one. **Undo** works before saving; on the DualSense also afterwards, as long as you do not unplug it, and you have to save again.
- It does not fix a worn stick: if it jitters or jumps, it has to be replaced.

> [!WARNING]
> Reading and the first calibration steps work on a real DualSense. Finishing, saving and undoing a calibration, and the other controllers, have only been tested on simulated ones.

### Updating the app

When it opens, the app asks GitHub whether there is a new version. If there is, **New:** and its number appear at the top right of the home screen. Nothing is downloaded until you press it and accept: the app then downloads the file, checks its SHA-256 hash, replaces the `.exe` and restarts. You can also press the version number to check at any time.

- It works from version 1.9. If you have an older one, download the new one by hand once and delete the old `.exe`: the program was renamed.
- The previous version stays as `ConsoleRepairToolkit.exe.anterior` until the new one opens correctly. If the new one does not open, remove `.anterior` from the name to go back.

The `.exe` is not signed, so Windows may show a warning when you open it. You can also build it yourself.

## Building

Run `compilar.bat`. It uses the compiler that ships with Windows and creates `ConsoleRepairToolkit.exe`.

| Folder | Contents |
|---|---|
| `app/` | Window, English texts (`Idioma.cs`), the points for each board (`Puntos.cs`), HDMI readings (`Hdmi.cs`), controllers (`Mando.cs`, `Haptica.cs`, `VistaMando.cs`) and updates (`Actualizador.cs`) |
| `firmware/` | Pico program, in MicroPython |
| `pruebas/` | `probar.bat FOLDER` tests the app and saves screenshots (needs internet); `prueba_firmware.py` tests the firmware with Python |

Code comments and names are in Spanish.

## How to help

Testing on real hardware helps the most. Open an issue with the console model, the board model, the Pico you used and the report saved by the app. Your own sharp photos of the points on EDM-03x, EDM-051/052 and PS5 Pro boards are also welcome.

## Credits and license

The code is under the [MIT](LICENSE) license. Work by others is listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md):

- Xbox reading is based on [PicoDurangoPOST](https://github.com/xboxoneresearch/PicoDurangoPOST) by the Xbox One Research Project. Its diagram, by ACE Console Repairs, is included.
- Photos: [iFixit](https://www.ifixit.com) (CC BY-NC-SA 3.0), [ConsoleServiceTool](https://consoleservicetool.com) and [Console Therapy](https://consoletherapy.co.uk). The app loads them from their sites and stores them in `%LOCALAPPDATA%\ConsoleRepairToolkit`.
- HDMI readings: [GPadTester](https://gpadtester.com/guides/console-hdmi-diode-test), checked against [Tech Tunnel](https://www.techtunnel.co.nz/blogs/news/ps5-hdmi-diode-mode-measurements-repair-reference-guide), [TronicsFix](https://www.tronicsfixforum.com/t/ps5-hdmi-no-signal/17231) and [XiRepair](https://www.xirepair.com/xbox-series-s-hdmi-port-replacement/).
- Reading and calibrating PlayStation controllers: [dualshock-tools](https://github.com/dualshock-tools/dualshock-tools.github.io) by the_al (MIT).
- Code descriptions: [uartcodes.com](https://uartcodes.com) and [errors.xboxresearch.com](https://errors.xboxresearch.com). They are community contributions, not official data.

Unofficial project, not affiliated with Sony, Microsoft or Raspberry Pi.
