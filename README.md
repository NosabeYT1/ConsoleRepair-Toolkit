# ConsoleRepair Toolkit

[English](README.en.md)

App de Windows para diagnosticar y reparar consolas. Tiene tres secciones:

- **Lectura por UART:** flashea una Raspberry Pi Pico y lee el historial de errores de PS5, los códigos de arranque (POST) de Xbox Series X y Series S por I2C, u otros equipos por UART de 3.3 V.
- **Puerto HDMI:** medidas de referencia de PS5, PS4, PS3 y Xbox, y cómo armar un adaptador para medirlo.
- **Probador de mandos:** pruebas para mandos de PlayStation y Xbox, y calibración de sticks para DualSense y DualShock 4.

La app está en español e inglés. Te pregunta el idioma la primera vez y puedes cambiarlo con **Idioma / Language**.

![Pantalla de inicio](docs/inicio.png)

> [!WARNING]
> **Beta: todavía no se ha probado con una consola real.** En una Raspberry Pi Pico real funcionan el flasheo, el cambio de modo, la autoprueba y el envío y recepción por UART; la lectura de códigos de una consola solo ha pasado pruebas simuladas.
> Un error de conexión puede dañar la consola o la Pico. Úsalo bajo tu propio riesgo, mide antes de conectar y no lo uses si no tienes experiencia soldando en placas.

## Qué necesitas

- Windows 10 u 11 de 64 bits. No hay que instalar nada más.
- Raspberry Pi Pico, Pico W, Pico 2 o Pico 2 W, y un cable USB de datos.
- Tres cables, soldador y multímetro.

## Conexiones

Todos los modos usan los mismos tres pines de la Pico. Elige el modo **antes** de conectar los cables a la consola.

| Pico | PS5 y otros equipos | Xbox (conector AARDVARK) |
|---|---|---|
| GP0 (pin 1) | RX | SDA, pin 3 |
| GP1 (pin 2) | TX | SCL, pin 1 |
| GND (pin 3) | GND | GND, pin 2 |

- Conecta solo señales y GND. **Nunca** unas 3V3, VSYS ni VBUS de la Pico con la consola.
- Solo señales de 3.3 V. Mide antes de conectar.
- Los puntos cambian según la placa (EDM-0xx en PS5). Pulsa **Ver los puntos** para ver la foto de tu modelo; [abajo](#qué-ps5-tengo) se explica cómo reconocerlo. Acércala con la rueda del ratón y arrástrala para moverla.
- EDM-051/052: las guías no coinciden en cuál es TX y cuál RX. Si no responde, intercambia esos dos cables.
- No hay foto de la PS5 Pro porque no encontré una fuente confiable.

## ¿Qué PS5 tengo?

La etiqueta de la consola, en la parte inferior cuando está en vertical, lleva un código CFI. Sirve de orientación:

| Etiqueta | Consola | Placa probable |
|---|---|---|
| CFI-10xx | Original | EDM-010 |
| CFI-11xx | Original | EDM-020 |
| CFI-12xx | Original | EDM-030 a 034 |
| CFI-20xx | Slim | EDM-040 o 041 |
| CFI-21xx o posterior | Slim | Sin confirmar; en una Slim reciente se ha visto la EDM-051 |
| CFI-70xx | Pro | Sin confirmar; no hay foto |

Las placas vienen de vendedores de repuestos y foros, no de Sony. Antes de soldar, busca el `EDM-0xx` impreso en la placa: si no coincide con la tabla, vale el de la placa.

## Uso

1. Descarga `ConsoleRepairToolkit.exe` de la [versión más reciente](https://github.com/NosabeYT1/ConsoleRepair-Toolkit/releases), ponlo donde quieras y ábrelo. No se instala. El idioma y lo que descarga (fotos, códigos y MicroPython) se guardan en `%LOCALAPPDATA%\ConsoleRepairToolkit`; si dejas de usar la app, puedes borrar esa carpeta. También hay un zip con el programa, las licencias y esta guía.
   Entra en **Lectura por UART** y elige la consola.
2. Mantén presionado BOOTSEL, conecta la Pico por USB y suelta. Pulsa **Flashear Pico**.
   La app descarga MicroPython 1.29.0 de micropython.org y comprueba su huella SHA-256.
3. Pulsa **Descargar códigos** una vez, para ver las descripciones.
4. Lee la consola:
   - **PS5:** déjala en reposo, con la fuente conectada, y pulsa **Leer errores**.
   - **Xbox:** enciéndela. Los códigos aparecen solos.

Para cambiar de consola basta con elegir otra opción; no hay que volver a flashear. El botón **← Inicio**, arriba a la izquierda en cada sección, vuelve al menú principal sin desconectar la Pico.

![Lectura por UART con datos de ejemplo](docs/captura.png)

### Probar la Pico y los cables

Con la Pico conectada y **sin la consola**, une entre sí las puntas de los cables de GP0 y GP1 y pulsa **Probar Pico y cables**. La app dice si todo funciona o qué revisar: cable suelto, contacto con GND, voltaje en los pines o un pin dañado.

Si llega voltaje a los pines, la Pico no envía nada. La prueba no revisa el cable de GND ni las soldaduras de la consola.

Si flasheaste la Pico con la versión 1.4, pulsa antes **Actualizar la Pico**.

### Revisar el puerto HDMI

> [!CAUTION]
> **¡NUNCA LO CONECTES CON LA CONSOLA ENCENDIDA!**
> Bajo ningún motivo. No basta con apagarla: desconéctala de la corriente y quita todos los cables. Puedes dañar el tester y la consola.

En el inicio, pulsa **Puerto HDMI**. No hace falta la Pico: la app muestra el valor normal de cada pin en modo diodo para que lo compares con tu tester, y qué revisar si sale en corto, abierto o distinto.

![Medidas de referencia del puerto HDMI de una PS5](docs/hdmi.png)

- Está en el orden de los testers de inserción USB-C de 24 contactos, como el MECHANIC. **Armar el adaptador** muestra cómo unir una clavija HDMI con una placa USB-C.
- Los valores son de la comunidad y de una sola consola por modelo. Otro tester o multímetro puede dar algo distinto: si puedes, compara con una consola igual que funcione.
- El adaptador del diagrama todavía no se ha probado con un tester y una consola reales.
- Un puerto con medidas normales todavía puede fallar por el chip HDMI.

### Probar y calibrar mandos

En el inicio, pulsa **Probador de mandos** y conecta el mando. No hace falta la Pico.

![Probador de mandos con datos de ejemplo](docs/mando.png)

| Mando | Pruebas | Calibrar los sticks |
|---|---|---|
| DualSense, DualShock 4 | Sí, por USB o Bluetooth | Sí, solo por USB y en mandos originales |
| DualSense Edge | Sí | No |
| Xbox | Sí | Con la app oficial [Xbox Accessories](https://www.xbox.com/accessories-app), si el modelo lo permite |

- Mide el centro (deriva), el ruido en reposo, la circularidad, el alcance de cada lado, los gatillos, los botones y la vibración. En los mandos de PlayStation muestra también las lecturas por segundo y la batería.
- En el dibujo, azul es una dirección que llega justo al borde, ámbar una que se queda corta y violeta una que se pasa del círculo. Al calibrar, las flechas indican hacia dónde mover los sticks.
- **Vibración:** en el DualSense eliges el tipo (grande o pequeña) y el lado (izquierdo, derecho o los dos), porque tiene dos actuadores iguales. En el DualShock 4 y en Xbox pruebas el motor grande (izquierdo), el pequeño (derecho) o los dos: son motores distintos y no se puede cambiar su lado. Los motores de los gatillos de Xbox no se prueban.
- La vibración por lado del DualSense usa la salida de audio del mando en Windows: si su volumen está bajo, se siente débil.
- La vibración de los mandos de PlayStation solo se prueba por USB.
- **Calibrar el centro** corrige un stick que no vuelve al medio. **Calibrar el recorrido** le enseña al mando hasta dónde llega.
- La calibración es temporal hasta que pulses **Guardar en el mando**, que reemplaza la que tenía. **Deshacer** funciona antes de guardar; en el DualSense también después, mientras no lo desconectes, y hay que volver a guardar.
- No arregla un stick gastado: si tiembla o salta, hay que cambiarlo.

> [!WARNING]
> En un DualSense real funcionan la lectura y los primeros pasos de la calibración. Terminarla, guardarla y deshacerla, y los demás mandos, solo se han probado con mandos simulados.

### Actualizar la app

Al abrirse, la app pregunta a GitHub si hay una versión nueva. Si la hay, en el inicio, arriba a la derecha, aparece **Nueva:** con el número. No descarga nada hasta que la pulses y aceptes: entonces baja el archivo, comprueba su huella SHA-256, reemplaza el `.exe` y se reinicia. También puedes pulsar el número de versión para buscar cuando quieras.

- Funciona desde la versión 1.9. Si tienes una anterior, descarga la nueva a mano una vez y borra el `.exe` antiguo: el programa cambió de nombre.
- La versión anterior queda como `ConsoleRepairToolkit.exe.anterior` hasta que la nueva se abre bien. Si la nueva no abre, quítale `.anterior` al nombre para volver.

El `.exe` no está firmado, así que Windows puede mostrar una advertencia al abrirlo. También puedes compilarlo tú.

## Compilar

Ejecuta `compilar.bat`. Usa el compilador que ya trae Windows y crea `ConsoleRepairToolkit.exe`.

| Carpeta | Contenido |
|---|---|
| `app/` | Ventana, textos en inglés (`Idioma.cs`), puntos de cada placa (`Puntos.cs`), medidas HDMI (`Hdmi.cs`), mandos (`Mando.cs`, `Haptica.cs`, `VistaMando.cs`) y actualización (`Actualizador.cs`) |
| `firmware/` | Programa de la Pico, en MicroPython |
| `pruebas/` | `probar.bat CARPETA` prueba la app y guarda capturas (necesita internet); `prueba_firmware.py` prueba el firmware con Python |

## Cómo ayudar

Lo más útil es probarlo con hardware real. Abre un issue con el modelo de la consola, el de la placa, la Pico que usaste y el reporte que guarda la app. También sirven fotos propias y nítidas de los puntos de EDM-03x, EDM-051/052 y PS5 Pro.

## Créditos y licencia

El código usa la licencia [MIT](LICENSE). Lo de otras personas está en [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md):

- La lectura de Xbox se basa en [PicoDurangoPOST](https://github.com/xboxoneresearch/PicoDurangoPOST), del Xbox One Research Project. Su esquema, de ACE Console Repairs, va incluido.
- Fotos: [iFixit](https://www.ifixit.com) (CC BY-NC-SA 3.0), [ConsoleServiceTool](https://consoleservicetool.com) y [Console Therapy](https://consoletherapy.co.uk). La app las carga de su sitio y las guarda en `%LOCALAPPDATA%\ConsoleRepairToolkit`.
- Medidas HDMI: [GPadTester](https://gpadtester.com/guides/console-hdmi-diode-test), contrastadas con [Tech Tunnel](https://www.techtunnel.co.nz/blogs/news/ps5-hdmi-diode-mode-measurements-repair-reference-guide), [TronicsFix](https://www.tronicsfixforum.com/t/ps5-hdmi-no-signal/17231) y [XiRepair](https://www.xirepair.com/xbox-series-s-hdmi-port-replacement/).
- Lectura y calibración de mandos de PlayStation: [dualshock-tools](https://github.com/dualshock-tools/dualshock-tools.github.io), de the_al (MIT).
- Descripciones de códigos: [uartcodes.com](https://uartcodes.com) y [errors.xboxresearch.com](https://errors.xboxresearch.com). Son aportes de la comunidad, no datos oficiales.

Proyecto no oficial, sin relación con Sony, Microsoft ni Raspberry Pi.
