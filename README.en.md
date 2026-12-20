<p align="center"><img src="docs/icon.png" width="96" alt=""></p>
<h1 align="center">Araton</h1>
<p align="center">Every colour, every tone in between and 19 effects for the keyboard of your Monster laptop.<br><a href="README.md">Türkçe</a></p>

![The Araton window: live keyboard and effects](docs/effects-en.png)

*Ara ton* is Turkish for mid-tone. Control Center offers a handful of colours and brightness steps. Araton drives the same keyboard directly and continuously, so you can pick any colour and colours blend without jumps.

## Install

1. Download **Araton-Setup** from the [latest release](https://github.com/Kaanahmet070/araton/releases/latest) and open it.
2. If Windows says it protected your PC, choose **More info**, then **Run anyway**. The program has no paid signature; all of its source is here.
3. On first start your keyboard shows test colours. Choose what you see and you are done.

Windows 10 (1903 or later) or Windows 11, 64-bit. No administrator rights needed. Monster's **Control Center** must be installed, because Araton reaches the keyboard through its driver. A **portable** zip is on the same page.

## Which laptops

Monster models built by **Clevo**, with a single-zone or three-zone RGB keyboard. Only the **Tulpar T7 V24.1** has been tested on real hardware so far. See the [model table](README.md#modeller) (Turkish) for the models that should work and those that do not. Other Clevo laptops with Control Center may work too. Without Clevo hardware Araton says so and sends nothing. It cannot tell a white or per-key RGB keyboard apart by itself: choose **White or none of these** in the first test.

Please [report your model](https://github.com/Kaanahmet070/araton/issues/new?template=model.yml), working or not.

## Is it safe

- Araton only sends keyboard light commands. Nothing in the code touches fans or power, and the [tests](tests/Program.cs) check that.
- It never goes online and collects nothing. It opens one port that only this computer can reach (127.0.0.1, UDP 47825), to talk to [Glimt](https://github.com/Kaanahmet070/glimt). Touch does not know which key you press, Music only reads loudness, Screen turns the picture into a colour and keeps nothing.
- If you quit during an effect, the keyboard returns to its Control Center colour. A plain colour stays.
- Effects flash at most three times a second. For live ones such as Music and Screen a limiter makes sure of it.

## Build

With the .NET SDK 8 or newer: `powershell -ExecutionPolicy Bypass -File build.ps1`. `Araton.exe --demo` runs without a keyboard.

Thanks to [tuxedo-drivers](https://github.com/tuxedocomputers/tuxedo-drivers) for documenting the commands. [MIT licence](LICENSE). Independent project, not affiliated with Monster Notebook or Clevo. Trademarks belong to their owners.
