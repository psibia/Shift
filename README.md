# Shift

**Switch keyboard layouts with Caps Lock on Windows 11.** Shift lives in the system tray. Each press selects the next available layout and turns off Caps Lock, so you can keep typing in lowercase.

[Русская инструкция](README.ru.md) · [MIT license](LICENSE.txt)

<p align="center">
  <img src="docs/Shift.en.png" width="424" alt="Shift settings showing the two keyboard shortcuts and the Start with Windows switch">
</p>

## Quick start

| Shortcut | Action |
| --- | --- |
| **Caps Lock** | Cycle through the currently available layouts and turn off Caps Lock. |
| **Shift + Caps Lock** | Toggle Caps Lock without changing the layout. Hold either Shift key first. |

Click the arrow in the system tray to open settings. Select **Record** beside either action, then press and release a key or combination. Press **Esc** to cancel. Shortcuts work across apps, so pick a key you rarely type.

Enable **Start with Windows** to launch Shift in the tray when you sign in. It is off by default. The interface follows your Windows display language and supports 20 languages. The first launch after installation opens a short guide. Select **?** to see it again.

## Games and compatibility

Right-click the tray icon and choose **Pause shortcuts** to release both shortcuts and remove the keyboard hook. A gray pause icon shows when Shift is paused. To close the app completely, choose **Quit**.

Shift uses Windows input APIs and does not require AutoHotkey. The default shortcuts use the physical Caps Lock key without generating keystrokes. Custom shortcuts can use [SendInput](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-sendinput) to toggle Caps Lock. Apps that handle their own input or run with elevated privileges may ignore [layout change requests](https://learn.microsoft.com/windows/win32/winmsg/wm-inputlangchangerequest). Compatibility with anti-cheat software has not been tested. Quit Shift before starting games with strict input rules.

## Build from source

On Windows 11, install the .NET SDK and the .NET Framework 4.8 targeting pack. Run these commands in PowerShell.

```powershell
dotnet build .\Shift.csproj -c Release
.\bin\Release\net48\Shift.exe
```

To create the per-user installer, install [Inno Setup](https://jrsoftware.org/isinfo.php) 6.7 or later and run `.\tools\BuildInstaller.ps1`. The installer is written to `dist\`.

## Tests

```powershell
dotnet build .\tests\Shift.Tests.csproj -c Release
.\tests\bin\Release\net48\Shift.Tests.exe
```

The tests cover shortcut handling, layout cycling, localized screens, startup settings and the welcome guide. They use an isolated registry key and send layout change requests to a test window. To check installation, upgrades and removal, build the installer and run `.\tests\TestInstaller.ps1` in a clean Windows profile.

## License

[MIT](LICENSE.txt). The interface and parts of the app are based on [Fjord](https://github.com/psibia/Fjord).
