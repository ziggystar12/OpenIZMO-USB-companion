# OpenIZMO

OpenIZMO is a Windows tray companion for Bazoo USB IZMO Hello Kitty and Family Guy Stewie figures. It uses the Windows HID driver and includes movement profiles and synthesized sounds for both characters. It works without the original CD or companion software.

## Install and pair

1. Install the x64 .NET 10 **Desktop Runtime**. [Microsoft .NET downloads](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
2. Download `OpenIZMO.exe` and put it in a folder where you can save files. [OpenIZMO releases](https://github.com/ziggystar12/OpenIZMO-USB-companion/releases)
3. Run `OpenIZMO.exe`. Right-click the notification icon, open **Settings**, and select your **Character**.
4. Choose **Pair USB figure** and confirm the detected device. If prompted to unplug and reconnect, reconnect only the figure you intend to use. OpenIZMO detects the figure in any USB port. When Windows assigns a new path after a move, confirm the new connection in **Settings**.
5. Choose **On** from the tray and type to trigger reactions. Use **Pause** to suspend reactions or **Quit** to close the companion.

The companion starts paused. When enabled, it reads key presses through Windows Raw Input to choose reactions locally and keeps no typing history.

## Sounds and icons

Both characters share four synthesized sounds for startup, typing, idle, and stopping. To select a different sound pack, choose a **Character** in **Settings** and click **Browse Sound Pack**. Open a `.knzf` bank or a `.zip` containing `sound.knzf` from media you have permission to use. OpenIZMO saves the choice for that character. **Use Built-in Sounds** restores the synthesized sounds for the selected character.

OpenIZMO uses generic Windows icons by default. To use your own standalone `.ico` files, quit the app and add the fields you want to `IzmoToy.json` beside `OpenIZMO.exe`. Keep the existing settings in the file. Paths can be absolute or relative to the executable. The program icon applies to app windows and the tray icon applies to the Windows notification area.

```json
{
  "HelloKittyProgramIcon": "icons/HelloKitty.Program.ico",
  "HelloKittyTrayIcon": "icons/HelloKitty.Tray.ico",
  "StewieProgramIcon": "icons/Stewie.Program.ico",
  "StewieTrayIcon": "icons/Stewie.Tray.ico"
}
```

## Build from source

Install the x64 .NET 10 SDK on Windows and run this from the repository root. [Microsoft .NET downloads](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

```powershell
dotnet publish .\Bench\IzmoLightTester.csproj -c Release -r win-x64 --no-self-contained `
    --artifacts-path .\Dist\Build -o .\Dist\Companion -p:PublishSingleFile=true
```

The executable is `Dist\Companion\OpenIZMO.exe`. On a workstation with a physical `D:\BuildWork\Temp` directory, `.\Build.ps1 Tester` prints the path to a separate build of the same executable. `.\Build.ps1 Diagnostics` builds the optional HID inspection utility.

A Hello Kitty figure has responded on physical hardware. The Stewie profile still awaits a physical test.

To add a character, give it an entry in `IzmoCharacter`, add its motion and key mappings in `IzmoActions`, and register its display name and optional assets in `IzmoProfile` and `ToyBinding`. Settings lists the registered characters automatically.

Thanks to Rafael Rivera for documenting Hello Kitty IZMO and recovering the original companion files. [Rivera’s IZMO write-up](https://withinrafael.com/2011/08/10/the-case-of-the-broken-hello-kitty-izmo-toy-part-1-of-2/)
