# Zapkin

A tiny battery app that reminds you to unplug your charger, and to plug it back in. For Windows and Mac.

[<img src="docs/download-windows.png" alt="Download for Windows" height="56">](https://github.com/SonwaneyY/Zapkin/releases/latest/download/Zapkin-Setup.exe)&nbsp;&nbsp;[<img src="docs/download-mac.png" alt="Download for Mac" height="56">](https://github.com/SonwaneyY/Zapkin/releases/latest/download/Zapkin.dmg)

![Zapkin at three moments. At 20% he says: About 40 minutes left. No pressure. At 100%: I'm full. You can pull the plug. Later, annoyed: I'm aging as we speak. Unplug me.](docs/zapkin.png)

## About

A laptop battery ages faster when it sits at 100% on the charger. I wanted something small that tells me when to unplug, so I made Zapkin: a little battery character who lives next to the clock and speaks up when it matters.

This repo holds the full source of both apps, the scripts that build them, and the page I designed the character on.

## Features

- Reminds you to plug in at 20% and to unplug at 100%. You can change both levels and add up to 10 of each.
- If you leave the charger in at 100%, he comes back after 2, 5, 5 and then every 10 minutes, and gets more annoyed each time.
- Click him to dismiss him. At 100% that buys you 10 minutes, then 20, then 30.
- Tells you roughly how long you have left when the battery is low.
- His speech bubble follows your light or dark theme.
- Starts when you sign in. No account, and the app never goes online.

## Install

Zapkin isn't signed with a paid certificate, so both systems show a warning the first time you open it.

### Windows 10 and 11

1. Download [Zapkin-Setup.exe](https://github.com/SonwaneyY/Zapkin/releases/latest/download/Zapkin-Setup.exe) and open it.
2. If Windows shows a warning, click **More info**, then **Run anyway**.
3. Click **Install**. It installs for your account only and doesn't need an admin password.

To uninstall, go to **Settings > Apps > Installed apps > Zapkin > Uninstall**. This also removes your settings.

### macOS 13 and newer

1. Download [Zapkin.dmg](https://github.com/SonwaneyY/Zapkin/releases/latest/download/Zapkin.dmg), open it, and drag Zapkin to Applications.
2. Open it from Applications. macOS will block it the first time.
3. Go to **System Settings > Privacy & Security** and click **Open Anyway**.

It runs on both Apple silicon and Intel. To uninstall, switch Zapkin off in its settings window, then drag it to the Trash.

## Usage

Zapkin sits next to the clock on Windows and in the menu bar on a Mac. Right-click the icon and choose **Manage** to open the settings:

<img src="docs/settings.png" alt="The settings window with the tabs Unplug, Plug in and Repeat, and a slider set to 100%" width="360">

- **Unplug** and **Plug in**: the battery levels he reminds you at.
- **Repeat**: how often he comes back while the charger stays in: Relaxed, Steady or Pushy.
- **On watch / Off duty**: the switch that turns all reminders on or off.
- **Preview reminder**: shows you what a reminder looks like.

If your laptop is set to stop charging early, at 80% for example, set the unplug level to that number. Otherwise the battery never reaches 100% and he never shows up.

## What's in the repo

| Path | What it holds |
|---|---|
| [`windows`](windows) | The Windows app, in C# and WPF. The app and its installer are the same file. |
| [`mac`](mac) | The Mac app, in Swift with AppKit and SwiftUI. |
| [`design`](design) | The character and all his reminders as a web page. Open `zapkin.html` in a browser to play with them. The scripts for the promo films are here too. |
| [`docs`](docs) | The pictures in this README. |
| [`index.html`](index.html) | The website, at [sonwaneyy.github.io/Zapkin](https://sonwaneyy.github.io/Zapkin/). |
| [`.github/workflows`](.github/workflows) | The build that runs on GitHub. |

The rules for when he speaks and what he says are in [`windows/reminder.cs`](windows/reminder.cs) and [`mac/Reminder.swift`](mac/Reminder.swift). The two files follow the same rules, so a change in one needs the same change in the other.

## Build from source

Neither app uses any packages or libraries beyond what comes with the system.

**Windows.** The build uses the C# compiler that comes with Windows, so there is nothing to install first. It writes `Zapkin Setup.exe`.

```bat
git clone https://github.com/SonwaneyY/Zapkin.git
cd Zapkin
windows\build.cmd
```

**Mac.** You need Apple's command line tools. It writes `Zapkin.dmg`.

```bash
xcode-select --install
git clone https://github.com/SonwaneyY/Zapkin.git
cd Zapkin
bash mac/build.sh
```

If you have an Apple developer account, the top of [`mac/build.sh`](mac/build.sh) explains how to sign the app.

GitHub builds both apps on every push to `main` and on every pull request, and checks that they start. Pushing a tag such as `v1.0.0` also publishes both files on the [Releases page](https://github.com/SonwaneyY/Zapkin/releases).

## Contributing

Found a bug or have an idea? [Open an issue](https://github.com/SonwaneyY/Zapkin/issues). Pull requests are welcome.

## License

[MIT](LICENSE). You can use, change and share the code, also commercially, as long as you keep the copyright notice. The website's font, [Familjen Grotesk](https://github.com/Familjen-Sthlm/Familjen-Grotesk), has its own license, the [SIL Open Font License](https://scripts.sil.org/OFL).
