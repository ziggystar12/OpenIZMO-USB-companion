# OpenIZMO

OpenIZMO is a companion for Bazoo USB IZMO Hello Kitty and Family Guy Stewie figures. The Windows tray app and macOS menu-bar app share the same movement profiles and synthesized sounds. Both use the operating system's HID support and work without the original companion software.

By John Swiderski - Mean Hamster Software

Special Thanks To [Rafael Rivera](https://withinrafael.com/2011/08/13/the-case-of-the-broken-hello-kitty-izmo-toy-part-2-of-2/)

## Install on Windows

1. Install the x64 .NET 10 **Desktop Runtime**. [Microsoft .NET downloads](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
2. Download `OpenIZMO.exe` and put it in a folder where you can save files. [OpenIZMO releases](https://github.com/ziggystar12/OpenIZMO-USB-companion/releases)
3. Run `OpenIZMO.exe`. Right-click the notification icon, open **Settings**, and select your **Character**.
4. Choose **Pair USB figure** and confirm the detected device. If prompted to unplug and reconnect, reconnect only the figure you intend to use. OpenIZMO detects the figure in any USB port. When Windows assigns a new path after a move, confirm the new connection in **Settings**.
5. Choose **On** from the tray and type to trigger reactions. Use **Pause** to suspend reactions or **Quit** to close the companion.

## Install on macOS

1. On an Intel or Apple silicon Mac running macOS 12 or later, download `OpenIZMO-macOS.zip`, unzip it, and move `OpenIZMO.app` to Applications. [OpenIZMO releases](https://github.com/ziggystar12/OpenIZMO-USB-companion/releases)
2. Launch OpenIZMO and open **Settings** from its menu-bar icon. Choose your **Character**, click **Pair USB Figure**, and confirm the connected IZMO. Pair again if you move the toy to a USB port that receives a new device location.
3. To try the figure first, select **Introduction** in Settings and click **Play Effect**. To enable typing reactions in other apps, choose **On** from the menu bar. When macOS prompts you, grant OpenIZMO access in **System Settings → Privacy & Security → Input Monitoring**, reopen OpenIZMO, then choose **On** again.

The Mac preview uses an ad hoc signature. If macOS blocks the first launch, open **Privacy & Security** and choose **Open Anyway** for OpenIZMO after confirming you downloaded it from the release above. [Apple Gatekeeper instructions](https://support.apple.com/en-us/102445)

On both systems the companion starts paused. **On** and **Pause** are available in Settings and from the tray or menu bar. The companion uses key codes to select reactions locally and keeps no typing history. **Pause** turns off keyboard monitoring.

## Hello Kitty hardware tests

Open **Settings → Hardware tests** to try **Wand LED**, **Hand Servo**, or **Wings** individually. **Idle Clip 4 Motion** replays the original F9 motion with sound muted. **Head Movement Check** compares the hand state with a factory state that adds the wing signal. Watch the head during both pulses. Independent head control is still unconfirmed.

Use **Wand On** to leave the wand powered and see its built-in color cycle. **Flash Wand** pulses the light on and off every 400 ms. The toy handles the color changes internally. **Wand Off**, **Pause**, and **Quit** end the wand mode. Typing reactions and other tests wait while a wand mode is active.

## Sounds and icons

Both characters share six synthesized sounds. Live typing uses a short typewriter clack for regular keys, a deeper clack for Space, and a bright carriage bell ding for Enter. Key sounds can play during the toy's short typing motions. The toy skips extra movement requests when it's busy so movements do not build up behind your typing. The full motion effects are available in Settings.

To select a different sound pack, choose a **Character** in **Settings** and click **Browse Sound Pack**. Open a `.knzf` bank or a `.zip` containing `sound.knzf` from media you have permission to use. OpenIZMO saves the choice for that character. Full effects use the selected pack. Live typing uses matching clips up to 250 ms and falls back to the built-in typewriter sounds for longer or missing clips. **Use Built-in Sounds** restores the synthesized sounds for the selected character.

On Windows, you can use your own standalone `.ico` files. Quit the app and add the fields you want to `IzmoToy.json` beside `OpenIZMO.exe`. Keep the existing settings in the file. Paths can be absolute or relative to the executable. The program icon applies to app windows and the tray icon applies to the Windows notification area.

```json
{
  "HelloKittyProgramIcon": "icons/HelloKitty.Program.ico",
  "HelloKittyTrayIcon": "icons/HelloKitty.Tray.ico",
  "StewieProgramIcon": "icons/Stewie.Program.ico",
  "StewieTrayIcon": "icons/Stewie.Tray.ico"
}
```

## Build on Windows

Install the x64 .NET 10 SDK on Windows and run this from the repository root. [Microsoft .NET downloads](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

```powershell
dotnet publish .\Bench\IzmoLightTester.csproj -c Release -r win-x64 --no-self-contained `
    --artifacts-path .\Dist\Build -o .\Dist\Companion -p:PublishSingleFile=true
```

The executable is `Dist\Companion\OpenIZMO.exe`. On a workstation with a physical `D:\BuildWork\Temp` directory, `.\Build.ps1 Tester` prints the path to a separate build of the same executable. `.\Build.ps1 Diagnostics` builds the optional HID inspection utility.

## Build on macOS

Install Apple's Xcode Command Line Tools. Run `bash Mac/Build.sh /path/to/output` from the repository root. The script creates a universal app and ZIP, then verifies both CPU slices and checks the shared resource data. [Apple command-line tools guide](https://developer.apple.com/documentation/xcode/installing-the-command-line-tools)

A Hello Kitty figure has responded on Windows. Physical testing of USB motion on macOS and testing with a Stewie figure are still pending.

New character motion profiles go in `Shared/Profiles.json`. Windows and macOS use the same action order and each app maps its own keyboard codes. Windows character registration lives in `IzmoProfile` and `ToyBinding`. The Mac Settings menu loads character names from the shared file.
