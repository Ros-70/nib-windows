# Nib for Windows: manifest

The single current record of this project. **Read this first in any new session, and update it in the same commit as any change it describes.** If it disagrees with the code, the code is right: fix the manifest.

Last updated: 1 January 2027

## 1. Where things stand

| | |
|---|---|
| Stage | **1, the trial.** v0.1-debug: pen writing, handwriting to text, resting eraser, restoring an Android backup |
| Waiting for | The owner tries the pen's delay and the accuracy on the laptop. Nothing of stage 2 before he approves |
| After that | Stages 2 to 6 are built without asking again, except for decisions that are truly the owner's |
| Releases | https://github.com/Ros-70/nib-windows/releases |

## 2. What it is

The Windows 11 version of Nib for Android v4.6 (private repo `Ros-70/nib`, finished and frozen: **read only, never change it**). Every feature, screen, name and behaviour is the same; `PARITY.md` has one line for each. Nothing is added, dropped or simplified without asking. Same look, no dark theme.

Made for an x64 2-in-1 laptop with Windows 11, a touch screen and an MPP 2.0 pen with two buttons, as laptop, tent and tablet, upright and sideways.

Rules:

- Speed of handwriting and recognition comes first.
- Notes and recordings never leave the laptop. The internet only for a one-time download. No account, cloud sync, AI summaries or translation. English only.
- Updates must never lose notes.
- Backups work both ways with Android v4.6.
- The owner does not code: small, plain steps, short replies.
- This repo is public: no personal details, no real notes.

Decided by the owner (1 Jan 2027): speech to text is left out. Recordings of lectures stay in the plan (stage 5).

## 3. Stages

1. Trial: writing, reading, resting eraser, restore.
2. Storage and library: folders, labels, covers, locking, daily backups, both directions checked with the real Android app. Needs a read-only key to the private repo's APK for the tests.
3. Writing page: all tools, shapes, text, tables, guides, templates, pictures, headings, links, endless page.
4. PDFs. Check the state of the PDF libraries first.
5. Recordings and study.
6. Exports, search, settings, guide, the last lines of `PARITY.md`; v1.0.

## 4. How it is made

C# and .NET 10. Screens in WPF; the page is a window of its own inside, because pen speed matters.

| Part | What it does |
|---|---|
| `src/Nib.Core` | Everything without a screen; tested by itself |
| `InkCanvas` | The writing surface's behaviour: pen, palm, resting eraser, neat shapes, zoom, scroll, undo |
| `InkCodec`, `NoteStore`, `Database`, `Vault`, `SealedAudio` | The same files as on Android: pages, library, locking |
| `StrokeRenderer`, `PageRenderer`, `Templates`, `TextLayout` | Drawing with SkiaSharp, the same library that Android uses inside, so pages look the same |
| `LineSplitter`, `Reading`, `Recognizer`, `PageReader`, `ShapeFinder`, `Eraser` | The Android rules for lines, numbers, arrows, shapes, erasing |
| `src/Nib/PageSurface` | The window of the page. Takes the pen's readings from Windows directly (WM_POINTER, with all in-between readings), draws with Direct3D and Direct2D into a screen buffer that waits at most one picture, and hands the newest piece of the line to Windows' ink trail ("Quick ink") |
| `src/Nib/TileLayer` | Finished ink in tiles, drawn on other threads |
| `src/Nib/WindowsInkReader` | Windows' handwriting recognizer, offline |
| `src/Nib/*View`, `Sheet`, `Controls`, `Theme.xaml` | Screens, dialogs, look |
| `installer/nib.iss` | One installer, no administrator rights |

Learned on the way:

- Windows' recognizer drops letters made of perfectly straight lines ("MINT" became ":"). `WindowsInkReader` adds an unsteadiness of a thirtieth of a millimetre.
- It joins numbers that stand apart ("36 90"); `Reading.SpaceNumbers` brings the space back from the gap on the page.
- Hints (ruled line, words before) made no difference in tests and are not given.
- Its COM objects must be released at once and on its own thread, or the program can fault while closing.
- Handwriting exists for English (United States) and (United Kingdom), not for English (India). Nib uses the first it finds, American first, as on Android.

## 5. Data

- Notes are in `%LOCALAPPDATA%\Nib notes`, apart from the program. Trials use `Nib DEBUG notes` and a name of their own, and never touch the real ones.
- Files and formats are exactly those of Android v4.6: page format 5 (1 to 4 open too), database version 7, backup format 5 (1 to 4 restore too). **Never change a format**: Android is frozen and has to open them.
- Android reads backups as a stream: every file in the zip must be compressed, never stored with its size behind it.
- Strokes carry calendar time, which ties them to recordings. Never change this.
- A restore first puts the old notes aside (`old-…`) and deletes them only when the restore is complete. One that was cut off is finished or taken back at the next start.

## 6. Build, test, release

- GitHub Actions on Windows; free, as the repo is public. A push to `main` tests the logic, builds the installer, uses the installed app with a simulated pen, fingers and mouse at 100 % and 150 %, installs over it as an update, checks that the notes are still there, and only then publishes.
- Branches named `try/…` do the same but never publish.
- The pictures of the last run are in the branch `screenshots`. Look at them before a release.
- For a release: raise `NibVersion` and `Version` in `Directory.Build.props`. Files are `nib-windows-v<version>-setup.exe`, trials `…-debug-setup.exe`. A version is never published twice.
- `tests/Nib.Tests/Data/android.nibbackup` was made by the Android app's own tests. It has no real notes.

## 7. Known limits and open points

- Only the laptop can show: the pen's delay, the real palm, the pen's buttons, real pressure, accuracy on real handwriting, tent and tablet. Settings has a box "For this trial" with what Nib measured.
- The test machines cannot show Windows' ink trail, so whether it helps, and sits exactly on the line, is only seen on the laptop.
- The installer is not signed, so Windows warns about an unknown publisher.

## 8. History

| Version | Date | Main changes |
|---|---|---|
| 0.1-debug | 1 Jan 2027 | The trial |
