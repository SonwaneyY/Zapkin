# Zapkin

**I'm a small battery. I tell you when to plug in and when to unplug, so your laptop's battery lasts longer.**

[<img src="docs/download-windows.png" alt="Download for Windows" height="56">](https://github.com/SonwaneyY/Zapkin/releases/latest/download/Zapkin-Setup.exe)&nbsp;&nbsp;[<img src="docs/download-mac.png" alt="Download for Mac" height="56">](https://github.com/SonwaneyY/Zapkin/releases/latest/download/Zapkin.dmg)

Free. Windows 10 and 11, or macOS 13 and newer. My first start needs one extra click: [here is why](#first-start).

![Three Zapkins. At 20% he says: About 40 minutes left. No pressure. At 100%: I'm full. You can pull the plug. Later, annoyed: I'm aging as we speak. Unplug me.](docs/zapkin.png)

## What I do

- **At 20%** I come up and tell you how long you have left.
- **At 100%** I tell you to unplug. Forget me, and I come back. Each time I take it a little more personally.
- **Plug in or unplug** and all is forgiven.
- **Click me** and a katana cuts me in half. Rude, but it works: I leave you alone for a while.

## Change my mind

Right-click my face by the clock (on a Mac: in the menu bar) and choose **Manage**. Set your own levels, add more of them, choose how soon I come back, or send me off duty.

<img src="docs/settings.png" alt="The settings window: On watch, with the tabs Unplug, Plug in and Repeat, and a slider set to 100%" width="360">

## First start

I'm not signed with a paid certificate, so your computer doesn't know me yet.

**Windows:** open `Zapkin-Setup.exe`. If Windows shows a warning, click **More info**, then **Run anyway**. Then click **Install**. I install for your account only and need no admin password. To remove me: Windows Settings > Apps > Installed apps > Zapkin > Uninstall.

**Mac (Apple silicon and Intel):** open `Zapkin.dmg`, drag me to Applications, and open me from there. macOS blocks me the first time: go to System Settings > Privacy & Security and click **Open Anyway**. To remove me: switch me off in my settings window, then drag me to the Trash.

The Mac app is built and started on GitHub's Macs, which have no battery. It has not been tried on a MacBook yet. If you have one, [tell me how it went](https://github.com/SonwaneyY/Zapkin/issues).

## Build it yourself

- **Windows:** run `windows\build.cmd`. It uses the compiler that comes with Windows and writes `Zapkin Setup.exe`.
- **Mac:** run `xcode-select --install` once, then `bash mac/build.sh`. It writes `Zapkin.dmg`. The top of the script says what to set for signing.

GitHub builds both on every push, installs them and checks that the app starts. A tag such as `v1.0.0` puts both files on the [Releases page](https://github.com/SonwaneyY/Zapkin/releases). `design` holds the page Zapkin was drawn on.

## License

Free and open source under the [MIT License](LICENSE).
