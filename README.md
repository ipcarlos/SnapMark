<p align="center"><img src="docs/snapmark.png" width="88" alt=""></p>
<h1 align="center">SnapMark</h1>
<p align="center">Capture a window, explain a bug with arrows, or turn a snippet of code into a shareable image.</p>
<p align="center"><a href="https://github.com/ipcarlos/SnapMark/releases/latest"><strong>Download for Windows x64</strong></a> · <a href="README.es.md">Español</a> · <a href="#keyboard-shortcuts">Keyboard shortcuts</a></p>

| Capture | Annotate | Share |
| --- | --- | --- |
| Select a region or window. Extract text with Windows OCR. | Add numbered steps, blur backgrounds or frame code with syntax highlighting. | Copy a PNG, save a file or choose an anonymous Imgur upload in 1.3.4. |

> **SnapMark 1.3.4** · The new installer includes .NET 10. No separate runtime download is required.

## Install and take your first screenshot

Windows 10 or 11 (x64). The 1.3.4 installer is about 60 MB. The Windows installer is currently unsigned. Download only from the official release page.

1. Open the [latest release](https://github.com/ipcarlos/SnapMark/releases/latest). Under **Assets**, download and run `SnapMark-Setup-1.3.4.exe` or the equivalent installer for the latest version. The `.sig` file is for the built-in updater.
2. Press **Ctrl + Print Screen**. Drag to select a region, then press **Enter**. You can also click a window or the desktop to capture a window or monitor directly.
3. Press **A** to draw an arrow or **T** to add text. Press **Ctrl + C** to copy the result or **Ctrl + S** to save it as PNG or JPEG.

Right-click the tray icon to open SnapMark, change settings, see your history, or start a capture with a 3, 5 or 10 second delay. Both global capture shortcuts can be changed in **Settings**.

## Share a link from either editor (1.3.4 preview)

Choose the **up arrow** beside Save in the image editor or **Beautify text**. Check the preview, choose **Upload image to Imgur**, then **Copy link**. Only the rendered PNG (up to 20 MB) is sent. Anyone with the URL can view it. Avoid private information. Anonymous uploads may be difficult to delete.

This experimental feature uses Imgur’s upload page in a private Microsoft Edge WebView2 session. It needs no extension or browser login. If the site requires interaction or changes its layout, the link may not be returned even if the image was uploaded. Avoid repeated submissions.

## What's new in 1.3.4

- Review your image in a draggable panel and start the upload with the centered button. A spinner stays visible while Imgur processes the image.
- The link slides into view. A green check confirms when the link has been copied to the clipboard.

## What's new in 1.3.3

- Upload a rendered image to Imgur from either editor (experimental).
- Install with .NET 10 included and choose whether to clear local data on uninstall.
- See the installed version in the redesigned update panel.

## What's new in 1.3.2

- Drag the **Color** panel by its title and keep it open while you draw. You can use **Color** and **Border** side by side. Press **Esc** to close the front panel.
- In **Settings → Updates**, choose **View changes** to read release notes in a separate, scrollable window. This option appears for updates offered after you install 1.3.2.

### Updating from an earlier version

| Installed version | How to update |
| --- | --- |
| 1.3.0 or later | Open **Settings → Updates → Check for updates**. Review the notes, choose **Download**, then **Install and restart**. |
| 1.2.1 or earlier | Run the [latest installer](https://github.com/ipcarlos/SnapMark/releases/latest) once to get the built-in updater. |

Open **Settings → About SnapMark** to see your installed version and its release notes. SnapMark checks for new stable releases daily by default. Turn off **Check for updates daily** to check manually instead. When a new version is available, the tray menu also shows it. You can skip a version or check manually to see it again.

Save your work and close open captures, pinned images and the text editor before restarting. The updater verifies the release signature and the downloaded installer before launching setup. If a download is interrupted, try again to resume it when the server supports partial downloads.

## Everyday workflows

| Task | Where to start |
| --- | --- |
| Switch languages | Choose **English** or **Spanish** using the flags on the home screen or in **Settings**. English is the default. The change takes effect immediately and is saved. |
| Edit an existing image | Open a file, drop it on the editor or paste it from the clipboard. If the longest side exceeds 2,000 pixels, SnapMark previews a proportional resize before opening it. |
| Annotate a screenshot | Add lines, arrows, shapes, highlights, text and numbered steps. Use **Spotlight** to dim the surrounding area. |
| Frame an image | Use **Beautify** to choose a gradient, padding, rounded corners and a shadow. **Best match** suggests backgrounds based on contrast. |
| Copy text from an image | Press **Ctrl + Shift + C** to run Windows OCR locally. Install the relevant Windows OCR language if needed. |
| Keep a reference visible | Press **Ctrl + P** to pin the image. Use the mouse wheel to zoom, right-click for actions or press **Esc** to close it. |
| Copy immediately after capture | In **Settings → After capturing**, select the quick card option to copy the image and show shortcuts for editing, saving and pinning. |
| Revisit a capture | Open **History** to reopen one of the last 30 captures and edit its annotations. You can delete entries, clear the history or disable it in Settings. |

### Edit photo backgrounds

Open **Background** in the image editor. On first use, SnapMark asks before downloading the tools in one setup with a shared progress bar. A fresh setup needs about **265 MB**. If the original cutout tool is already installed, the additional download is about **41 MB**. After setup the tools work offline.

- **Remove** makes the background transparent. Save as PNG to retain transparency.
- **Replace** puts a color or gradient behind the subject.
- **Blur** keeps the subject sharp. Choose **Uniform** for consistent blur or **Smart depth** for blur that varies with estimated distance. Use **Pick a focus point** to keep another distance in focus.
- **Edge softness** controls the transition around the subject. **Edge offset** expands the outline with positive values and contracts it with negative values. Set both to zero to use the original outline.

Open **Refine** to paint an area as **Background** or **Subject**. In Blur mode, **Protect** keeps an area sharp without adding it to the cutout. Choose **Select object**, click an object, and use **Next** to compare three proposed selections. Press **Enter** to apply or **Esc** to discard the preview. Use the brush to correct missed details.

### Turn text or code into an image

Press **Ctrl + T** to open **Beautify text**. Paste text or code, or drop a text file into the window. SnapMark can detect the language from the content or a file name such as `app.js`. Choose a language manually if needed.

Adjust the font, line spacing, theme, background and export scale. Code mode includes indentation and line numbers. Text mode includes alignment and width. Copy the image, save it, pin it or press **Ctrl + E** to annotate it in the image editor.

## Keyboard shortcuts

### Capture

| Shortcut | Action |
| --- | --- |
| `Ctrl + Print Screen` | Start a capture from anywhere |
| `Ctrl + Shift + Print Screen` | Capture the previous region again |
| Hold `Shift` before selecting | Measure distances on screen |
| `C` before selecting | Copy the color under the cursor as a hex value |
| Arrow keys / `Ctrl` + arrow keys | Move / resize the selected region |
| `Enter` or double-click the selection | Confirm the capture |
| `Esc` | Clear the selection or cancel capture |

### Image editor

| Key | Tool | Key | Tool |
| --- | --- | --- | --- |
| `V` | Select | `P` | Pen |
| `A` | Arrow | `H` | Highlighter |
| `C` | Curved arrow | `T` | Text |
| `L` | Line | `N` | Step numbers |
| `R` | Rectangle | `B` | Blur |
| `E` | Ellipse | `X` | Pixelate |
| `F` | Spotlight | `K` | Crop |

| Shortcut | Action |
| --- | --- |
| `Ctrl + N` / `Ctrl + O` / `Ctrl + V` | Capture / open / paste |
| `Ctrl + C` / `Ctrl + S` | Copy / save |
| `Ctrl + Z` / `Ctrl + Y` | Undo / redo |
| `Ctrl + P` | Pin to screen |
| `Ctrl + Shift + C` | Copy recognized text |
| `Ctrl + T` | Open Beautify text |
| `Ctrl` + mouse wheel | Zoom |
| `Ctrl + 0` / `Ctrl + 1` | Fit to window / actual size |
| `X` while refining | Switch between background and subject |
| `[` / `]` while refining | Decrease / increase brush size |

## Privacy and local storage

Local editing requires no account or analytics. Optional uploads contact Imgur and its website providers after confirmation. Capturing, editing, text recognition and background processing happen locally. Update checks contact GitHub and include the app version. Optional background downloads contact GitHub and Hugging Face. These requests do not include your images or text.

| Location | Contents |
| --- | --- |
| `%APPDATA%\SnapMark\settings.json` | Preferences, language, shortcuts and update settings |
| `%LOCALAPPDATA%\SnapMark\History` | Capture images, thumbnails and editable annotation data |
| `%LOCALAPPDATA%\SnapMark\Models` | Background removal, object selection and depth estimation tools |
| `%LOCALAPPDATA%\SnapMark\Updates` | Downloaded installers and partial updates |

History is enabled by default. Disable it in Settings and clear existing entries in History. The 1.3.4 uninstaller offers to remove local data.

**Before sharing sensitive material**, crop out confidential details and inspect the exported image. Blur and pixelation can leave information recognizable. History can retain the underlying capture even when an annotation covers part of it.

## Build from source

For authorized development on Windows, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). [Inno Setup 6.7.3](https://jrsoftware.org/isinfo.php) is needed to package an installer. Close the running tray instance before starting a development build.

```powershell
dotnet run --project src\SnapMark
.\build.ps1
.\build.ps1 -SelfContained:$false
```

The standard build produces `publish\SnapMark.exe` and, when Inno Setup is available, an installer under `dist\`. The default build includes the runtime. Only the smaller framework-dependent build checks for .NET 10 Desktop Runtime. Use `-InnoCompiler` to specify the path to `ISCC.exe` if it is outside the default locations.

### Publish a signed update

The publisher uses PowerShell 7 on Windows and the existing **SnapMark.ReleaseSigning.v1** ECDSA key in the current user's Windows key store. Keep an encrypted backup outside the repository. Existing clients trust the corresponding public key.

1. Update the version in the project, app fallback, build script, installer and README. Use a three-part version higher than the installed release.
2. Build the reviewed source with `.\build.ps1 -Version X.Y.Z -SignUpdate`, replacing `X.Y.Z` with that version.
3. Create a draft GitHub release tagged `vX.Y.Z`. Attach `dist\SnapMark-Setup-X.Y.Z.exe`, `dist\SnapMark-Setup-X.Y.Z.exe.sig` and the generated `.sha256` file without renaming them.
4. Write plain-text release notes with an `[en]` section followed by an `[es]` section. Verify both uploaded files and publish as the latest stable release.

The updater checks the detached signature over the version and SHA-256 digest, then verifies the installer against that digest before launching it. The detached signature is specific to SnapMark's updater and does not replace Windows Authenticode.

### Project layout

| Path | Purpose |
| --- | --- |
| [src/SnapMark](src/SnapMark) | WPF app, settings, localization and update notifications |
| [Core](src/SnapMark/Core) | Image processing, OCR, capture history and update verification |
| [Editor](src/SnapMark/Editor) | Image editor, annotations and undo history |
| [Overlay](src/SnapMark/Overlay) | Capture overlay, countdown, pinned images and quick cards |
| [UI](src/SnapMark/UI) | Language picker, home screen, tray menu and shared controls |
| [installer](installer) | Inno Setup packaging |
| [tools](tools) | Icon generation and release signing |

## License

Copyright © 2026 Carlos Izquierdo. All rights reserved. The source is publicly visible for viewing only. See [LICENSE](LICENSE) for the terms and [font licenses](src/SnapMark/Assets/Fonts/LICENSES.md) for bundled fonts.
