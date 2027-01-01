# POE2FilterAudioImage

POE2FilterAudioImage is a Windows desktop app that displays an image, animation, or muted video when it detects a custom loot filter sound in Path of Exile 2.

## Shared profiles

Both editors offer **Shared profiles**. The original Local Profile works offline without an account. A maintainer must [configure the Worker and Discord login](cloud/SETUP.pt-BR.md) and build the app with its public endpoint before online features are available.

Sign in through Discord in your default browser. Allow it to open POE2FilterAudioImage to finish automatically. If prompted, use Open app. Both editors register the poe2filteraudioimage URL scheme for the current Windows user when starting login. Older builds must update to use shared profiles. Join with an invitation, then activate one subscription at a time. Only the configured owner creates profiles and manages members. Editors select which changes to publish. Sync before publishing if someone else updated the profile.

The active subscription checks for changes on startup and every 15 minutes. Unrelated local edits stay private. When the same alert has changed on both sides, use **Sync now** to keep the entire local alert or take the published version. Remote deletions of customized alerts require individual confirmation. A previous local snapshot can be restored after an in-place sync.

Shared profiles send alert settings, audio references and visual media to the configured Worker. They exclude audio files, loot filters, local paths and quality preferences. Each member needs the matching sounds on their own PC. The service stores Discord IDs, usernames, memberships, sessions, invitations and revision metadata. Sign out to end the session. Revoking membership blocks future downloads without deleting files already on a member's PC.

Choose **General → Detection method** in the main editor or **Detection method** in Legacy. Both editors save the same choice locally. Only one method triggers overlays at a time.

| Method | When to use it | Windows permissions |
| --- | --- | --- |
| **ETW** (recommended for reliability) | Identifies the file opened by PoE 2, even for quiet or overlapping alerts. | Windows may ask to elevate the collector. |
| **Audio** (default) | Works without elevation. Quiet sounds, combat noise and closely spaced drops can make it less reliable. | No administrator approval required. |

### How detection works and what it observes

**ETW** uses Event Tracing for Windows. The app extracts its embedded POE2FileMonitor.exe into a temporary subfolder under the user's local application data and compares it with the embedded copy. It first tries normal permissions. If Windows denies tracing access, it asks to run just the collector as administrator. Leave the editor running as a normal user. If you decline or the collector fails, the editor switches to audio, saves that choice and notifies you. Choose ETW again to retry.

While monitoring with active alerts, the collector subscribes to file creation/open events for the game PID. It compares file paths in memory with configured alert paths and the selected .filter path. With fewer than three configured sounds, it can also watch sounds from that filter (up to 12 sound paths total) to recognize bulk loading. Only configured sounds can trigger overlays. It sends matching indices and timestamps plus status messages over a local named pipe. It does not read the contents of game files, inspect game memory or upload detection data. The editor stops game audio capture in ETW mode. Pausing, switching to audio or exiting the game stops tracing. An approved elevated helper stays idle and can resume with updated paths or a new game PID without another prompt. It exits when you quit the app, including from the tray. No credentials or permanent elevation are saved. A new app session or a terminated helper may require fresh approval. Windows may show an unknown publisher for the collector.

Each matching **OPEN** outside a detected preload gets its own chance roll, including repeated opens of the same sound while a previous alert is visible. **READ** blocks never trigger overlays. Five drops of one MP3 produced five opens in an initial user test. This is not a guarantee for every file or game version. Cached playback may produce no open.

To avoid showing every alert at character login, ETW ignores sounds for 1.5 seconds after the game opens the selected filter. It also checks for three distinct sounds within 80 ms (both sounds within 25 ms if only two are monitored). After a burst, monitoring resumes after 250 ms of quiet, with a bounded timeout. Repeated opens of one sound alone do not count as a burst. This heuristic adds a short delay, can miss genuine simultaneous drops or triggers during loading, and may not recognize a slow preload without a filter event.

**Audio** uses WASAPI process loopback for PoE 2 and its child processes. If process capture is unavailable, the app does not fall back to recording system-wide audio. Sensitivity and audio duplicate suppression apply only in this mode.

## Getting started

Launch **POE2FilterAudioImage.exe** for the tabbed editor or **POE2FilterAudioImage.Legacy.exe** for the previous interface. Both use the same settings. Opening either executable again requests activation of the running window. Close it before switching editors.

1. Extract the release ZIP and keep `ffmpeg.exe` and `NAudio.dll` next to `POE2FilterAudioImage.exe`. Place your visual media in the `Images` folder.
2. Launch the app and select the same local loot filter you use in the game. The app looks in `Documents\My Games\Path of Exile 2` by default.
3. Open **Alerts → Add Alert**. Under **Category / sound**, choose a filter section and audio file. Review the associated items, then select a media file.
4. Click **Preview** to check the visual effect. Click **Create Alert** to register the sound with the detector.
5. Run Path of Exile 2 in borderless windowed mode on your primary monitor. Check the detector status for the game process ID (PID).
6. Trigger the configured sound in the game. The detection history shows the time, sound, and either ETW or the audio similarity score.

The app reconnects automatically when the game restarts. If you click **Pause monitoring**, capture stays paused until you click **Resume monitoring**.

The interface defaults to English. To switch to Brazilian Portuguese, select **Português (BR)** under **Language**. The app remembers your preference.

## Updates

Users on v0.7 or earlier must install the first updater-enabled release manually. Exit the running app and extract the full ZIP into a writable folder, keeping your Images folder. Do not run the app from inside the ZIP.

**General → Check for Updates** checks the latest stable release on GitHub. Legacy has the same controls below the language selector. Startup checks are on by default. Turn them off in either editor to use only manual checks. This preference is shared by both editors. Checks send a request to GitHub with the app version in the user agent. They do not upload filters, media or profiles.

Review the release notes and choose **Update Now** or **Later**. If the game is running, the startup check uses a Windows notification. If notifications are disabled, use the manual button. Save or cancel pending drafts first. On confirmation, the app verifies the signed manifest and ZIP, closes, replaces both editors and their dependencies, and reopens the editor you were using. Monitoring pauses during restart. The updater does not replace Images, profiles, presets or settings.

## Start with Windows

Enable **Start with Windows** under **General** or below the language selector in Legacy. The editor you enable opens when you sign in. Both editors share one shortcut in your Windows Startup folder. To switch editors or move the app, uncheck the option and enable it again from the desired executable.

## Minimize to the notification area

Minimize either editor to hide it from the taskbar. Monitoring keeps its current state. Click the app icon near the Windows clock (check the hidden icons arrow) or launch the app again to restore it. Right-click the icon for **Open** and **Exit**. The window close button still exits the app.

## Media, search and sizing

Open either dropdown and type part of a category, item, sound or media filename directly in its search field. Escape cancels the selection. Choose a suggestion with the mouse or use the arrow keys and Enter. Each A–Z checkbox switches between alphabetical and original order. Click anywhere on a slider to set its value.

The Images folder accepts PNG, JPEG, BMP, GIF, static or animated WebP, MP4, MOV, WebM and MKV. Video and WebP support uses FFmpeg. Codec support depends on the build. Video soundtracks stay muted, including during audio previews. Video and animated WebP use a 30 fps output timeline. The last frame stays visible until the alert ends unless looping is enabled.

- Choose a preset or type dimensions such as 860x326 in the preset box and press Enter. Turn off **Lock aspect ratio** for exact, stretched dimensions. When locked, adjusting one dimension calculates the other. The **Scale** slider resizes both dimensions together, even when unlocked. At 200%, 860x326 becomes 1720x652. Existing profiles keep their original sizing until edited.
- Use **Play** and **Pause** under the preview for GIFs and videos. Select **Eyedropper** to pause on the original frame, then click a color to apply **Chroma key**. You can also enter a hexadecimal color. Tune tolerance, edge softness and spill removal. The preview stays paused on the sampled frame until you press **Play**. The original file stays unchanged.
- Choose **Performance diagnostics** to see application CPU usage, peak audio processing time per block, and the last frame interval. CPU usage excludes the game and FFmpeg child processes. To investigate stutters, compare the same preview with the game open, first while monitoring and then paused.

## Animation Editor

Select a saved alert, open **Overlay → Animation Editor** (also available in Legacy), then select **Presets**. Choose Entry, Hold or Exit, pick an effect and click **Apply effect**. For example, combine Corner and Pop on entry, Float during the hold and Fade on exit. Each effect replaces keys on its own tracks within that phase. **Overlay test** plays the draft on your primary screen. **Save** applies it to the alert. **Cancel** discards timeline edits.

- Double-click a timeline row to add a key, drag a diamond to retime it or enter a time in milliseconds and use **+ ◆**. X and Y locate the image center as percentages of the screen. Drag the image to move it, the gold handle to resize and the blue handle to rotate. Scale is relative to the overlay dimensions.
- Select a key or segment to edit its easing. Drag the two gold handles in **Graph Editor** to adjust the speed curve. Use **F9** for Easy Ease, **Shift+F9** for Ease In and **Ctrl+Shift+F9** for Ease Out. Space toggles playback. Ctrl+C/V copies a key to the selected track and time, Delete removes it and Ctrl+Z/Y undoes or redoes edits.
- **Length** sets the reference timeline. The alert duration controls actual playback. Fixed timing preserves entry and exit and adjusts the hold. Absolute timing preserves milliseconds. Proportional timing scales the entire timeline. Short alerts compress movements to fit without rewriting saved keys. Enable **Sync with media loops** to restart the animation at each media loop when looping is enabled.
- Opacity keys replace fades and multiply the overall opacity. Remove all opacity keys to restore fades. Animated alerts can overlap. Alerts without animation retain automatic placement.
- In **My animations**, enter a name and use **Save as** to store a full timeline. Select a saved preset to apply it, rename, duplicate, delete or export it as a `.poeanim` file. Import adds a preset to the local library. Profiles include the animation of each saved alert.

## Alert settings

Click a saved alert in the list to load its settings. Changes to the image and controls are applied and saved automatically. Select another alert to switch rules. Each sound has one associated media file, even if it appears in multiple filter categories.

- **Show once per sound** lets you set the display duration. The GIF loops in the same window and fades in and out only once. In Audio mode, after a match the detector ignores that sound for the full length of the audio file, even if another item triggers it. Other sounds remain active. In ETW mode this setting controls visual playback only.
- **Duration** is automatic for GIFs when **Show once per sound** is off. The app plays one cycle, uses 100 ms for frames with missing or zero delays, and shortens the fades proportionally if needed.
- **Opacity (%)** sets the maximum opacity from 0% to 100%. Older profiles default to 100% opacity with **Show once per sound** off.
- **Display chance (%)** controls how often a detected sound triggers the visual alert. Each detection gets an independent roll. At 0% the alert never appears automatically. At 100% it always appears. Previews bypass this setting. The probability does not affect the game's audio or detection sensitivity.
- **Sensitivity (%)** controls how closely the game audio must match the reference. Increase it if the app misses alerts or decrease it if you see false positives.

Alerts appear in the center of the primary monitor. Additional alerts appear to the sides when space allows.

## Overlay quality

Choose **General → Overlay quality** to set the local default. In Legacy, use **Global overlay quality**. Each alert starts with **Use Global Settings**. Select a different mode in the alert editor to override it, or return to **Use Global Settings** to inherit future changes. Both editors share these preferences locally. Exported profiles omit them. Importing keeps the local override for a matching sound and uses the global setting for new sounds.

| Mode | Rendering |
| --- | --- |
| Full Quality (default) | Keeps the original decoding limits and animation timing. |
| Adaptive | Selects a starting quality from screen coverage and concurrent alerts, then accounts for delayed updates. Alerts covering at least 75% of the screen start in Performance. Resolution changes apply on subsequent alerts. This mode does not measure game FPS. |
| Quality | Reduces the decode target to 85%, up to 1920 pixels on the longest side. |
| Balanced | Targets 65%, up to 1440 pixels, with animation updates about every 33 ms. |
| Performance | Targets 45%, up to 960 pixels, with animation updates about every 42 ms. |

On Windows x64, the app uses Direct3D 11 and DirectComposition to display cached textures in a separate click-through window. The native renderer is embedded in the executable and loaded from a temporary DLL. If hardware composition is unavailable the app falls back to WPF. Check performance diagnostics for the active renderer, the last live alert mode and its decoded dimensions. Game FPS may still change when Windows composites a visible overlay.

The lower modes reduce internal resolution only when the source and requested size warrant it. They keep the configured on-screen dimensions, trajectory and alert duration. Small decode targets up to 256 pixels are preserved.

## Settings and profiles

The app automatically saves your alerts, selected filter, current selections, control values, language, and pause state in `%LOCALAPPDATA%\POE2FilterAudioImage\settings.json`. The previous version is kept in `settings.json.bak`.

Use **Export profile…** to share your rules and visual media in a `.poeprofile` file. The package contains JSON settings and visual media. Recipients need their own loot filter and matching audio files.

### Importing a profile

1. Select your local loot filter.
2. Click **Import profile…** and open the `.poeprofile` file directly.
3. If any sounds already have alerts, confirm that you want to replace those rules or cancel the entire import. Unrelated rules stay intact.

The app reuses identical images with matching filenames. If the contents differ, it adds a numeric suffix to the imported filename.

The app looks for sounds in the selected filter's folder and the default PoE 2 folder. If a file is missing, the affected alert stays suspended. Restore the file and click **Refresh audio and images / videos** to reactivate it. Other alerts remain available.

Import limits are 2,000 rules, 1 MiB of JSON, 64 MiB per media file, and 256 MiB of uncompressed media in total.

## Detection and filter limitations

The audio detector searches the first two seconds of each reference file for the audible onset and compares up to 180 ms of audio against the game signal. Normalized correlation helps account for volume differences. Loud combat effects, changes in playback speed or tone, and similar reference sounds can cause missed detections or false positives. Duplicate suppression can also skip closely spaced repetitions of the same sound.

The filter parser supports `Show` blocks with quoted `BaseType` values before `CustomAlertSound` or `CustomAlertSoundOptional`. It groups sounds under the main numbered section headings.

## Development

Run `./setup-media.ps1` once to download and verify the Windows x64 LGPL build of FFmpeg. The script also accepts a verified ZIP via `-Archive`. Keep `ffmpeg.exe`, `FFmpeg-LICENSE.txt` and `FFmpeg-NOTICE.txt` together in the output folder. Before redistribution, review the [FFmpeg licensing guidance](https://ffmpeg.org/legal.html) and provide the corresponding sources and build instructions.

The app uses WPF. Run `./build.ps1` from the repository root in PowerShell on Windows with the 64-bit .NET Framework 4.x compiler, Visual Studio C++ x64 Build Tools and a Windows SDK. The native overlay uses the static C++ runtime. The script builds both executables in `bin`, copies NAudio 1.10.0 and its license, and runs the basic tests. The alternative .NET 10 SDK project has not been validated on the development machine.

- Run `./probe.ps1` to test process isolation. It plays two brief, low-volume signals from separate processes.
- Pass MP3 or WAV paths to `bin/Tests.exe` to test individual sounds mixed with synthetic noise. Pass a GIF path to preview the overlay.

### Source layout

- `src/Frontend/Legacy` contains the previous window and editor. The in-game overlay lives in `src/Frontend/Overlay`.
- `src/Frontend/Views` and `ViewModels` contain the blank MVVM skeleton. The main window, styles and alert library live in `src/Frontend/Desktop`.
- `src/Backend` handles audio capture, detection, filter parsing, media decoding and storage. It uses Windows dispatcher and imaging APIs.
- `src/Shared` contains models, interfaces and language helpers.

The build checks that Backend and Shared compile together without Frontend or PresentationFramework. The check produces `obj/CoreCheck.dll` for development only.

To add a view, pair a plain WPF `UserControl` in `Views/ExampleView.xaml` with an `ExampleViewModel` derived from `ViewModelBase`. The build embeds the XAML as a resource. `ViewLoader.Create(new ExampleViewModel())` loads it and sets its data context. Use bindings without `x:Class` or code-behind. The regression tests load the blank views independently of the startup window.

The standalone prototype in the repository root's `legacy` folder captures system-wide audio.

### Desktop editor

Build both versions with `./build.ps1`. Run `./package.ps1` after building to create a ZIP with both editors, dependencies, license files and an empty Images folder. Keep NAudio and FFmpeg beside the executable. Both interfaces share the same local settings, media, filter files and audio detector. Close older releases before starting either build. The updated executables allow one instance per Windows user.

Use **General** to select a filter, refresh files, pause monitoring or check diagnostics. **Alerts** edits existing alerts and **Overlay** adjusts the selected alert. Changes to saved alerts are automatic. **Add Alert** opens a temporary **New Alert** tab. You can switch tabs without losing the draft. **Create Alert** registers the sound and asks before replacing an existing rule. **Cancel** discards the draft. **Profiles** imports and exports real `.poeprofile` files.

Run `./bin/POE2FilterAudioImage.exe --check` from the repository root to exercise the editor with isolated test data. Review `obj/preview-result.txt` and the rendered tabs in `obj/preview-*.png`.

### Publishing signed updates

1. Set the numeric version in `src/Shared/ReleaseVersion.cs` (for example `0.8` or `0.8.1`). Run `./build.ps1` and review the test results before signing.
2. On the release maintainer's Windows account, run `./package.ps1 -Release`. The output is in `bin/release-v<version>/`. Plain `./package.ps1` makes an unsigned development ZIP only.
3. Upload the versioned ZIP from the release directory to a draft GitHub release. Match the tag to the version exactly, including the leading v. Do not recompress the ZIP or remove its comment.
4. **Only for the v0.8.2 bridge**, also upload the generated `update.json` and `update.sig` before publishing. Older clients need these to authenticate the bridge ZIP. Once a ZIP-only version becomes latest, clients still on v0.8.1 or earlier must install v0.8.2 or newer manually.

Starting with v0.8.2, the updater downloads only the versioned ZIP. Its 4096-byte ZIP comment contains a signed manifest and RSA signature. The updater uses the pinned certificate in `update-public.cer` to authenticate the manifest, verifies the ZIP bytes preceding the comment and checks the SHA-256 digest of every allowed file. The installer repeats verification before replacement. This is separate from Windows Authenticode. Only the public certificate belongs in source control.

The private key is in the maintainer's Windows CurrentUser personal certificate store. To export a password-protected backup, run `./update-key.ps1 -Backup 'X:\Backups\POE2-updates.pfx'` with your own secure destination outside the repository. Enter the password at the prompt. Store the PFX offline and keep the password separately. Recover it by importing it into the signing account's personal certificate store. Do not share the PFX or put it in a release. Losing the key and its backup requires a manual installation to establish a new trusted key.

### Experimental file access monitor

In Audio mode, open **General → File access monitor** (also available in Legacy). Select a local filter first. Start with PoE 2 running. The monitor snapshots existing WAV and MP3 references under the filter directory. Restart it after changing filters or restarting the game.

- **LastAccess ?** is an indirect filesystem notification. It may be delayed, missing or caused by unrelated programs.
- **ETW** tries the current account first. If it stops or produces no reads for 15 seconds, **Retry ETW as admin** requests Windows approval for the embedded collector alone. The collector filters by game PID and correlates file objects with the selected paths. Stop or close the diagnostic window to end collection.
- Wait for **ETW READY**, reload the filter and observe the initial burst. Clear the log, then mark ten repeated drops of the same item, alternating sounds and close pairs. Compare **OPEN** and **READ** timestamps against **DROP** and **AUDIO**. Audio matches require active monitoring and configured alerts. Test preview playback as a negative control.
- Reads are I/O operations. Playback may be cached or split into blocks. This comparison tool is available in Audio mode. Its diagnostic events never trigger overlays. The last 200 log lines stay in memory while the window is open.
