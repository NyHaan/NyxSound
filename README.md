<p align="center"><img src="img/bateria.png" alt="NyxSound: una calavera de letras con los G435 puestos, junto al historial de la batería" width="100%"></p>

<p align="center">
  <b>Controla tus Logitech G435 desde Windows: batería, volumen, micrófono y pruebas de sonido.</b><br>
  Una sola app, sin instalar nada más.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/NyxSound-1.0-e124ff?style=for-the-badge&labelColor=19191b" alt="NyxSound 1.0">
  <img src="https://img.shields.io/badge/Windows-10_y_11-e124ff?style=for-the-badge&labelColor=19191b" alt="Windows 10 y 11">
  <img src="https://img.shields.io/badge/Receptor-USB-e124ff?style=for-the-badge&labelColor=19191b" alt="Receptor USB">
  <img src="https://img.shields.io/badge/licencia-MIT-e124ff?style=for-the-badge&labelColor=19191b" alt="Licencia MIT">
</p>

<p align="center">
  <a href="https://github.com/NyHaan/NyxSound/releases/latest"><b>Descargar</b></a> ·
  <a href="#qué-hace"><b>Qué hace</b></a> ·
  <a href="#instalar"><b>Instalar</b></a> ·
  <a href="#compilar"><b>Compilar</b></a> ·
  <a href="#la-batería"><b>La batería</b></a>
</p>

NyxSound es la hermana de [NyxPad](https://github.com/NyHaan/NyxPad), la app para el DualSense.

## Cómo se ve

| Sonido | Micro |
|:---:|:---:|
| <img src="img/sonido.png" alt="Página Sonido, con el volumen general y el de cada programa"> | <img src="img/micro.png" alt="Página Micro, con el nivel de lo que oye"> |
| El volumen general, la salida y cada programa | Lo que oye el micro, y una grabación para oírte |

| Prueba | Opciones |
|:---:|:---:|
| <img src="img/prueba.png" alt="Página Prueba, con los tonos para cada lado"> | <img src="img/opciones.png" alt="Página Opciones, con batería, color y arranque"> |
| Tonos para cada lado y un barrido de graves a agudos | Batería, color de la luz y arranque con Windows |

<sub>La batería y los niveles de las capturas son simulados.</sub>

## Qué hace

| Página | Para qué sirve |
|---|---|
| **Sonido** | Volumen general, por dónde suena Windows y volumen de cada programa. |
| **Micro** | Volumen, silencio, nivel en vivo y una grabación de cuatro segundos que no se guarda. |
| **Prueba** | Comprueba el lado izquierdo, el derecho y un barrido de 20 Hz a 20 kHz. |
| **Batería** | Cuánto te queda en horas, cuánto dura de verdad una carga y el historial de cada una. |
| **Botones** | Qué hace cada botón de los G435. |
| **Opciones** | Lectura automática, aviso al 15 %, color de la luz y arranque con Windows. |

Los audífonos del dibujo se iluminan con lo que suena en cada lado. Las dos ranuras de la copa izquierda se encienden cuando te oye el micro.

## Instalar

1. Baja `NyxSound.exe` de la [última versión](https://github.com/NyHaan/NyxSound/releases/latest).
2. Ponlo en una carpeta propia: ahí guarda sus ajustes y el historial.
3. Conecta el receptor USB, enciende los audífonos y ábrelo.

Necesita Windows 10 u 11 de 64 bits. No instala drivers.

> [!NOTE]
> El programa no está firmado, así que Windows puede avisar la primera vez que lo abras. Si prefieres no fiarte del archivo, compílalo tú: es un solo paso.

## La batería

- **Leerla corta el sonido y el micro menos de un segundo.** Es cosa del receptor. Por eso la app solo la lee sola cuando no suena nada y ningún programa usa el micro.
- **El porcentaje es aproximado:** sale del voltaje, y mientras cargan marca de más.
- **Las horas se aprenden con el uso.** Hasta gastar un 10 %, la app usa las 18 horas que anuncia Logitech. Solo cuenta el tiempo con la app abierta, aunque sea junto al reloj.
- El historial se guarda en `historial.csv`, al lado del programa. Puedes abrirlo con Excel.

Solo funciona con el receptor USB, no por Bluetooth. El volumen lateral, el límite de 85 dB y el silencio del botón no se pueden leer ni cambiar desde el PC.

> [!IMPORTANT]
> Está hecho y probado con **unos** G435 en Windows 10. No se conecta a internet ni toca el firmware.

## Compilar

No hace falta instalar nada: usa el compilador que ya trae Windows.

```powershell
.\fuente\compilar.cmd
```

Deja `NyxSound.exe` en la carpeta principal.

| Archivo | Qué contiene |
|---|---|
| `Receptor.cs` | La lectura de la batería por el receptor USB |
| `Historial.cs` | El uso, las cargas y lo que duran de verdad |
| `Audio.cs` | Volúmenes, niveles y programas de Windows |
| `Prueba.cs` | Los tonos y la grabación |
| `Nucleo.cs` | Lo que sigue funcionando junto al reloj |
| `App.cs`, `Ventana.xaml` | La ventana y sus páginas |
| `Dibujo.cs`, `Ornamentos.cs` | Los audífonos, la calavera y el marco |

## Créditos y licencia

El código se publica con licencia [MIT](LICENSE). La lectura de la batería se apoya en el trabajo de [endes](https://dev.to/endes/usb-hid-down-the-rabbit-hole-logitech-g435-dongle-33if) y [deddroid](https://github.com/deddroid/logitech-g435-battery); su licencia está en [LICENCIAS.txt](LICENCIAS.txt).

La licencia no cubre lo que es de otros: la calavera, la rama de espinas y las letras góticas salen de imágenes de sus autores.

NyxSound es un proyecto personal, sin relación con Logitech. Logitech y G435 son marcas de Logitech.
