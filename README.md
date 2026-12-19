# POE2FilterAudioImage

POE2FilterAudioImage is a Windows desktop app that displays an image or animated GIF when it detects a custom loot filter sound in Path of Exile 2.

The app uses WASAPI process loopback to capture audio from the game and its child processes. If process capture is unavailable, the app does not fall back to recording system-wide audio.

## Getting started

1. Extract the release ZIP and keep `NAudio.dll` next to `POE2FilterAudioImage.exe`. Place your GIF, PNG, or JPEG files in the `Images` folder.
2. Launch the app and select the same local loot filter you use in the game. The app looks in `Documents\My Games\Path of Exile 2` by default.
3. Under **Category / sound**, choose a filter section and audio file. Review the associated items, then select an image or GIF.
4. Click **Preview overlay** to check the visual effect. Click **Add or update alert** to register the sound with the detector.
5. Run Path of Exile 2 in borderless windowed mode on your primary monitor. Look for **Monitoring** followed by the game's process ID (PID).
6. Trigger the configured sound in the game. The detection history shows the time, sound, and similarity to the reference audio.

The app reconnects automatically when the game restarts. If you click **Pause monitoring**, capture stays paused until you click **Resume monitoring**.

The interface defaults to English. To switch to Brazilian Portuguese, select **Português (BR)** under **Language**. The window reopens in the selected language and remembers your preference.

## Alert settings

Click a saved alert in the list to load its settings. Changes to the image and controls are applied and saved automatically. Click **Done editing** to leave edit mode or select another alert. Each sound has one associated image or GIF, even if it appears in multiple filter categories.

- **Show once per sound** lets you set the display duration. The GIF loops in the same window and fades in and out only once. After a match, the detector ignores that sound for the full length of the audio file, even if another item triggers it. Other sounds remain active.
- **Duration** is automatic for GIFs when **Show once per sound** is off. The app plays one cycle, uses 100 ms for frames with missing or zero delays, and shortens the fades proportionally if needed.
- **Opacity (%)** sets the maximum opacity from 0% to 100%. Older profiles default to 100% opacity with **Show once per sound** off.
- **Display chance (%)** controls how often a detected sound triggers the visual alert. Each detection gets an independent roll. At 0% the alert never appears automatically. At 100% it always appears. Previews bypass this setting. The probability does not affect the game's audio or detection sensitivity.
- **Sensitivity (%)** controls how closely the game audio must match the reference. Increase it if the app misses alerts or decrease it if you see false positives.

Alerts appear in the center of the primary monitor. Additional alerts appear to the sides when space allows.

## Settings and profiles

The app automatically saves your alerts, selected filter, current selections, control values, language, and pause state in `%LOCALAPPDATA%\POE2FilterAudioImage\settings.json`. The previous version is kept in `settings.json.bak`.

Use **Export profile…** to share your rules and visual media in a `.poeprofile` file. The package contains JSON settings and images. Recipients need their own loot filter and matching audio files.

### Importing a profile

1. Select your local loot filter.
2. Click **Import profile…** and open the `.poeprofile` file directly.
3. If any sounds already have alerts, confirm that you want to replace those rules or cancel the entire import. Unrelated rules stay intact.

The app reuses identical images with matching filenames. If the contents differ, it adds a numeric suffix to the imported filename.

The app looks for sounds in the selected filter's folder and the default PoE 2 folder. If a file is missing, the affected alert stays suspended. Restore the file and click **Refresh audio and images** to reactivate it. Other alerts remain available.

Import limits are 2,000 rules, 1 MiB of JSON, 64 MiB per media file, and 256 MiB of uncompressed media in total.

## Detection and filter limitations

The detector searches the first two seconds of each reference file for the audible onset and compares up to 180 ms of audio against the game signal. Normalized correlation helps account for volume differences. Loud combat effects, changes in playback speed or tone, and similar reference sounds can cause missed detections or false positives. Duplicate suppression can also skip closely spaced repetitions of the same sound.

The filter parser supports `Show` blocks with quoted `BaseType` values before `CustomAlertSound` or `CustomAlertSoundOptional`. It groups sounds under the main numbered section headings.

## Development

The app uses WPF. Run `./build.ps1` from the repository root in PowerShell on Windows with the 64-bit .NET Framework 4.x compiler. The script builds `bin/POE2FilterAudioImage.exe`, copies NAudio 1.10.0 and its license, and runs the basic tests. The alternative .NET 10 SDK project has not been validated on the development machine.

- Run `./probe.ps1` to test process isolation. It plays two brief, low-volume signals from separate processes.
- Pass MP3 or WAV paths to `bin/Tests.exe` to test individual sounds mixed with synthetic noise. Pass a GIF path to preview the overlay.

The standalone prototype in `legacy` captures system-wide audio.
