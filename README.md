# Zapkin

Zapkin is a small battery character who tells you when to plug in and when to unplug.

![A short film: Zapkin tells you when the battery is low, when it is nearly full and when it is full. Left plugged in, he comes back. One click sends him away for ten minutes. He keeps coming back until the charger comes out, then says thanks.](docs/zapkin.webp)

- **Charging:** he comes at 95% and 100%. Stay plugged in at 100% and he comes back, firmer each time.
- **On battery:** he comes at 20% and 10%.
- **The corner glows:** while he is out, the bottom left corner of the screen lights up.
- **Click him** and he goes away until the next level. Plug in or unplug and he says thanks.
- **Right-click his face** by the clock and choose **Manage** to change the levels, how often he comes back, or turn him off.

## Get it

Download from the [Releases page](https://github.com/SonwaneyY/Zapkin/releases/latest).

**Windows 10 and 11:** open `Zapkin-Setup.exe` and click **Install**. It installs for your account only and needs no admin password. The file is not code signed, so Windows shows a warning first: click **More info**, then **Run anyway**. To remove it: Windows Settings > Apps > Installed apps > Zapkin > Uninstall.

**Mac (macOS 13 or newer, Apple silicon and Intel):** open `Zapkin.dmg`, drag Zapkin to Applications, and open it from there. The app is not signed with an Apple developer certificate, so macOS blocks it the first time: go to System Settings > Privacy & Security and click **Open Anyway**. To remove it: turn it off in its settings window, then drag it to the Trash.

On a Mac he comes down from his own icon in the menu bar. The Mac app is built and started on GitHub's machines, which have no battery. It has not been tried on a MacBook yet.

## Build it

- **Windows:** run `windows\build.cmd`. It uses the compiler that comes with Windows and writes `Zapkin Setup.exe`.
- **Mac:** run `xcode-select --install` once, then `bash mac/build.sh`. It writes `Zapkin.dmg`. The top of the script says what to set for signing.

GitHub builds both on every push, installs them and checks that the app starts. A tag such as `v1.0.0` puts both files on the Releases page.

`design` holds the page the character was drawn on and the film above (`design/film.html`). `docs/zapkin.mp4` is the film as a video.

## License

Free and open source under the [MIT License](LICENSE).
