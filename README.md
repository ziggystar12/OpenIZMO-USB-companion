# OpenIZMO

OpenIZMO is a Windows tray companion for the Bazoo USB IZMO Hello Kitty and Family Guy Stewie figures. It uses the Windows HID driver to play original movement patterns and sounds from your own IZMO software archive.

The companion starts paused. Right-click its notification icon for **On**, **Pause**, **Quit**, and **Debug**. **Debug → Character** switches the movement patterns, sounds, and icons between Hello Kitty and Stewie. Debug also provides original effect previews, output tests, and a custom hex report editor.

While **On** is active, the companion uses Windows Raw Input to choose toy reactions. It processes presses in memory and keeps no typing history.

## Build on Windows

Install the x64 .NET 10 SDK to build and the x64 Windows Desktop Runtime on the PC running the companion. [Microsoft .NET 10 downloads](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

```powershell
dotnet publish .\Bench\IzmoLightTester.csproj -c Release -r win-x64 --no-self-contained -o .\Dist\Companion
```

The executable is `.\Dist\Companion\IzmoLightTester.exe`. The `.\Build.ps1 Tester` helper also supports builds on workstations with `D:\BuildWork\Temp`. It uses the original Hello Kitty Explorer icon when the validated private archive is available.

## Pair your figure

1. Run the command below once with the figure unplugged and again after plugging it in. Identify the two newly present **Interface Path** values.
2. Copy the figure’s `MI_01` path into `LightInterface` and its `MI_00` path into `DataInterface` in an `IzmoToy.json` file beside the executable.
3. Set the archive path for the character you want to run. Relative archive paths are resolved from the executable’s directory.

```powershell
pnputil /enum-interfaces /enabled /class '{4d1e55b2-f16f-11cf-88cb-001111000030}' |
    Select-String -Pattern 'HID#VID_1130&PID_0202&MI_0[01]'
```

```json
{
  "LightInterface": "<MI_01 HID interface path with backslashes escaped for JSON>",
  "DataInterface": "<MI_00 HID interface path with backslashes escaped for JSON>",
  "OriginalArchive": "..\\..\\PrivateInputs\\Rivera-Hello-Kitty.zip",
  "StewieArchive": "..\\..\\PrivateInputs\\Stewie-Izmo.zip"
}
```

`1130:0202` is shared by other devices. Confirm which paths appear when you plug in your IZMO, and keep using that USB port. [Microsoft PnPUtil command reference](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax#enum-interfaces) · [USB ID Repository](https://usb-ids.gowdy.us/read/UD/1130/0202)

## Original software archives

Provide compatible original files you have permission to use. The program validates the executable revision before reading its assets. OpenIZMO uses the executable as a data source and runs its own Windows companion code.

| Character | Required ZIP entries | Supported executable SHA-256 |
| --- | --- | --- |
| Hello Kitty | `Hello Kitty.exe`, `sound.knzf` | `AF4308D1BCDE5AB27EB2AB5EA571E34062DA05360D07B78C60A8CFC9D28756BF` |
| Stewie | `Family Guy IZMO.exe`, `sound.knzf` | `03BA6A35C4AE2771C9B703335AFAA940160CEC2CB68B6481581AD3BBF96CA389` |

`PrivateInputs/`, `Dist/`, and `IzmoToy.json` are local ignored paths. The public repository contains source and setup instructions.

## Run and check

Launch `IzmoLightTester.exe`, then choose **On** from the tray. Use **Debug → Character** to choose Stewie. The companion starts with Hello Kitty selected. `--debug` opens the Debug window on launch. `--check` validates the paired HID interfaces and installed profiles without playing an effect. The separate `IzmoDiagnostics.csproj` console project reports HID interface capabilities.

Both profiles passed software checks. Physical testing confirmed a response from a Hello Kitty figure during the original startup sequence. A physical Stewie figure remains untested.

Thanks to Rafael Rivera for the Hello Kitty IZMO research and for recovering the original companion files. [Rivera’s USB write-up](https://withinrafael.com/2011/08/10/the-case-of-the-broken-hello-kitty-izmo-toy-part-1-of-2/) · [Archived Stewie software](https://archive.org/details/stewie-usb-toy-filez)
