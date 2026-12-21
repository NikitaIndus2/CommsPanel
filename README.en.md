# CommsPanel — keep your comms close

[Русский](README.md) · **English**

A compact communications overlay for **Windows 10/11 x64**. View Windows notifications from Discord and Telegram, browse TeamSpeak 3 channels and chats, and open the websites you need alongside a game.

**by Никита Индус / Nikita Indus**

![CommsPanel promotional interface visualization](assets/CommsPanel-banner.png)

> The banner is a promotional visualization, not an exact application screenshot. The current application UI is in Russian; this repository provides Russian and English documentation.

**[Download the ready-to-run EXE](https://github.com/NikitaIndus2/CommsPanel/releases/latest)** · [User guide](docs/USER_GUIDE.en.txt) · [Source code](src/CommsPanel)

## Features

- A combined Windows notification feed for Discord and Telegram, with separate service tabs.
- TeamSpeak 3: channel hierarchy, members, search, channel switching, server/channel/private text chats, and microphone controls through ClientQuery.
- A websites tab with custom HTTPS addresses and a default GTAW MDC entry.
- Resizable window, always-on-top option, saved position and preferences.
- Two themes: Professional and Police MDT.
- A gaming mode that passes mouse input through the overlay.
- An optional floating indicator for responses from the local Happ proxy.

## Quick start

1. Download `CommsPanel-v2.1.2.exe` from [Releases](https://github.com/NikitaIndus2/CommsPanel/releases/latest) and run it. The standalone EXE does not require the .NET SDK.
2. Open the communication clients you use. Enable Windows notifications for Discord and Telegram. Choose system notifications in Telegram if your client offers that option.
3. For TeamSpeak 3, enable the **ClientQuery** plugin. If its key is not detected automatically, enter it through **Настройка** (Setup) in the TeamSpeak tab.
4. Use **borderless windowed mode** in your game.
5. Press `Ctrl + Alt + I` to enable mouse passthrough before playing. Toggle it back to interact with the overlay or its websites.

The websites tab requires **Microsoft Edge WebView2 Runtime**. Discord, Telegram Desktop and TeamSpeak 3 continue running as normal applications; you do not need all three to use the overlay.

## Controls

| Action | Control |
| --- | --- |
| Show / hide the panel | `Ctrl + Alt + Space` |
| Toggle interaction / mouse passthrough | `Ctrl + Alt + I` |
| Move the panel | Drag its header |
| Resize | Drag an edge or use **Размер** (Size) |
| Settings and theme | `?` |
| Hide to tray | Close button |
| Quit completely | **Выход** (Exit) in the tray menu |

The app starts in interactive mode. Mouse passthrough covers the entire overlay, including input fields and websites. Showing the panel with `Ctrl + Alt + Space` restores interaction. Exit an older instance from its tray menu before starting a new version to avoid hotkey conflicts.

## Limitations

- Discord and Telegram display **notifications saved by Windows**, not full chat history. The notification database is not a stable documented API and Windows updates can affect parsing.
- Reply opens the normal client. A draft can be copied to the clipboard; you select the chat, paste and send manually.
- Discord microphone control uses `Ctrl + Shift + M`; a confirmed mute state may be unavailable. TeamSpeak 3 mute state is read through ClientQuery.
- TeamSpeak 6 is not directly supported. TS3 features depend on your server permissions.
- Intended for windowed or borderless games. Compatibility, camera behavior and anti-cheat behavior are not guaranteed for every game.
- The Happ indicator confirms a response from the local proxy, not remote server or Internet connectivity.
- The EXE is not signed with a publisher certificate.

## Local data

Preferences and website data are stored under `%LOCALAPPDATA%\CommsPanel`. If saved, the ClientQuery key is protected with Windows DPAPI. The panel's notification history stays in memory. Do not publish your key, local profile or website sign-in data.

## Build from source

Requires Windows and the **.NET 10 SDK**. The first dependency restore requires access to NuGet.

```powershell
git clone https://github.com/NikitaIndus2/CommsPanel.git
cd CommsPanel
powershell -ExecutionPolicy Bypass -File .\src\CommsPanel\Build.ps1
```

Standalone output: `src\CommsPanel\dist\CommsPanel.exe`.

To run the built-in protocol, notification and simulated ClientQuery tests:

```powershell
$appPath = Join-Path $PWD 'src\CommsPanel\dist\CommsPanel.exe'
$reportPath = Join-Path $PWD 'self-test.txt'
Start-Process -FilePath $appPath -ArgumentList @('--self-test', ('"{0}"' -f $reportPath)) -WindowStyle Hidden -Wait
Get-Content .\self-test.txt
```

These tests do not replace testing with live accounts and your game.

Main files: `MainForm.cs` for the window and tabs; `Ui.cs` for themes; `TeamSpeakBridge.cs` for ClientQuery; `NativeNotifications.cs` for Windows notifications; `OverlayInput.cs` for mouse passthrough; `WebsitesView.cs` for websites; `LocalSettings.cs` for preferences.

## Version 2.1.2 validation

The distributed executable passed its self-test: protocol and notification handling, local ClientQuery handshake, channel hierarchy, microphone toggling and private-message recipient checks. This test did not verify real in-game camera behavior.

## Licensing

Source code is published for inspection. A separate project license has not been selected. Third-party terms are included in [licenses.txt](src/CommsPanel/licenses.txt) and in the application settings window. CommsPanel is an independent project and is not an official client of the listed services.
