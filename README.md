# DisplayMage

A small Windows tray app that rotates wallpapers on each display from its **own folder**, on its own schedule.

## Build

Requires the .NET 8 SDK (`winget install Microsoft.DotNet.SDK.8`).

```
dotnet build -c Release
```
Output: `bin\Release\net8.0-windows\DisplayMage.exe`

For a single exe you can put anywhere:
```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```
Output: `bin\Release\net8.0-windows\win-x64\publish\DisplayMage.exe`
(Add `--self-contained true` if you want it to run without the .NET runtime installed. The exe will be larger.)

## Use

- On first run the Settings window opens. Each connected display gets its own box with folder, interval, shuffle and subfolders options. **Identify displays** flashes the number and name on each screen.
- The tray icon menu has a submenu per display (Next / Previous / show current picture / open folder / time until next change), plus *Next wallpaper on all displays*, *Pause rotation*, *Settings…* and *Exit*.
- Double-click the tray icon to open Settings. Launching the exe again while it's running also opens Settings.
- **Start DisplayMage when I sign in** adds a per-user Run entry. No admin rights are needed.

## Notes

- Displays are remembered by Windows' monitor device path. When you plug the external monitor back in, it picks up its own folder again.
- Windows applies a single *picture fit* (Fill/Fit/Stretch/…) to all displays. That's a Windows limitation.
- If Windows' own Background setting is on *Slideshow* or *Windows Spotlight*, it will fight DisplayMage. Set it to **Picture** once.
- Supported: jpg, jpeg, jfif, png, bmp, gif, tif, tiff, webp. Hidden/system files are skipped.
- Settings live in `%APPDATA%\DisplayMage\settings.json`.

## License

MIT. See [LICENSE](LICENSE).
