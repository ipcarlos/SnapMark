<div align="center">

# 📸 SnapMark

**Capture, annotate and share screenshots on Windows, all in a few seconds.**

Lightweight · Fast · Works offline · ~10 MB installer

![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?logo=windows&logoColor=white)
![.NET 8](https://img.shields.io/badge/.NET-8-512BD4?logo=dotnet&logoColor=white)
![Version](https://img.shields.io/badge/version-1.3.0-brightgreen)
![License](https://img.shields.io/badge/license-All%20rights%20reserved-lightgrey)

</div>

---

## ✨ What can it do?

| | |
|---|---|
| 🌐 **Language** | Switch between English and Español on the home screen or in Settings. English is the default. SnapMark remembers your choice. |
| 🎯 **Smart capture** | Pick an area, a window or a whole monitor. A magnifier shows exact pixels, coordinates and colours. |
| ✏️ **Annotate** | Arrows, shapes, text, highlighter, numbered steps, blur and pixelate to hide private details. |
| 🎨 **Beautify** | Add a gradient background, rounded corners and a shadow in one click. Great for docs and social posts. |
| 💻 **Beautiful code snippets** | Paste code or text and get a polished card with syntax highlighting for 20+ languages. |
| 🧠 **AI background** | Remove, blur or replace the background of a photo. Adjust edge softness and offset, use Smart depth for distance-aware blur, or open Refine and choose Protect to keep objects sharp. Select object offers three previews. Runs 100% on your PC. |
| 🔤 **Copy text (OCR)** | Grab the text from any screenshot, offline. |
| 📌 **Pin to screen** | Keep a screenshot floating on top of your other windows while you work. |
| 🕘 **History** | Reopen your last 30 captures with the annotations still editable. |

---

## 🚀 Getting started

1. Download the latest installer from [**Releases**](https://github.com/ipcarlos/SnapMark/releases) and run it.
   No admin rights needed.
2. Press **`Ctrl` + `Print Screen`**.
3. Drag to select an area, annotate it, then press **`Ctrl` + `C`** to copy or **`Ctrl` + `S`** to save.

That's it! 🎉

> **Requires** Windows 10/11 and the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)
> (the installer checks it for you).

---

## ⌨️ Handy shortcuts

### Capturing

| Shortcut | Action |
|---|---|
| `Ctrl` + `Print Screen` | New capture |
| `Ctrl` + `Shift` + `Print Screen` | Repeat the last area |
| `Enter` / double-click | Confirm selection |
| `C` | Copy the colour under the cursor (HEX) |
| `Shift` (hold) | Smart ruler, to measure things on screen |
| `Esc` | Cancel |

### Editing

| Key | Tool | Key | Tool |
|---|---|---|---|
| `V` | Select | `P` | Pen |
| `A` | Arrow | `H` | Highlighter |
| `C` | Curved arrow | `T` | Text |
| `L` | Line | `N` | Step numbers |
| `R` | Rectangle | `B` | Blur |
| `E` | Ellipse | `X` | Pixelate |
| `F` | Spotlight | `K` | Crop |

| Shortcut | Action |
|---|---|
| `Ctrl` + `C` / `Ctrl` + `S` | Copy / Save |
| `Ctrl` + `Z` / `Ctrl` + `Y` | Undo / Redo |
| `Ctrl` + `P` | Pin to screen |
| `Ctrl` + `Shift` + `C` | Copy text (OCR) |
| `Ctrl` + `T` | Beautify text / code |
| `Ctrl` + wheel | Zoom |

All capture shortcuts can be changed in **Settings** (right-click the tray icon).

---

## 🔒 Privacy first

- Images and text are processed **on your computer**. No accounts, image uploads or analytics.
- SnapMark checks GitHub Releases daily for updates. You can turn this off in Settings and still check manually. GitHub receives the network request and app version. Downloading and installing each update requires your approval.
- The AI background feature downloads its tools **once** (≈265 MB, or ≈41 MB if you have the original cutout tool, after you agree)
  and works offline from then on.
- Blurred and pixelated areas stay hidden, even from OCR.

---

## 🛠️ Build from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).
[Inno Setup 6](https://jrsoftware.org/isinfo.php) is optional and only needed for the installer.

```powershell
dotnet run --project src\SnapMark   # run in development
.\build.ps1                         # build the app + installer
.\build.ps1 -SelfContained          # bundle .NET (no prerequisites, bigger file)
```

The output goes to `publish\` (app) and `dist\` (installer).

### Publishing a signed update

The publisher uses PowerShell 7 on Windows with the existing **SnapMark.ReleaseSigning.v1** ECDSA key in the current user's Windows key store. Keep an encrypted backup of this key outside the repository. A different key cannot sign updates for existing clients.

1. Build the reviewed source with `./build.ps1 -Version X.Y.Z -SignUpdate`. Use a three-part version higher than the installed version.
2. Create a draft GitHub release tagged `vX.Y.Z` and attach both `dist/SnapMark-Setup-X.Y.Z.exe` and `dist/SnapMark-Setup-X.Y.Z.exe.sig`. Keep the filenames unchanged.
3. Use plain text for the release notes. Start the English section with `[en]` and the Spanish section with `[es]`. Publish as the latest stable release after testing.

The app checks the detached signature over the version and SHA-256 digest, then verifies the installer against that digest before launching it. This signature is specific to SnapMark's updater and does not replace Windows Authenticode. Versions through 1.2.1 need one manual upgrade to get the updater.

<details>
<summary>📁 Project structure</summary>

```
src/SnapMark
  App.xaml(.cs)          tray icon, global hotkey, capture flow
  Core/                  screen capture, settings, OCR, AI background, image tools
  Overlay/               selection overlay, pin window, quick card
  Editor/                editor window, annotations, undo/redo
  UI/                    shared controls (colour picker, icons, menus)
  Assets/Fonts/          bundled open-source fonts (see LICENSES.md)
installer/SnapMark.iss   Inno Setup script
tools/make-icon.ps1      regenerates the app icon
```

</details>

---

## 📄 License

© 2026 Carlos Izquierdo. **All rights reserved.**
The source code is shared for viewing only: copying, modifying or distributing it without
written permission is not allowed. See [LICENSE](LICENSE) for details.

---

<div align="center">

Made with ❤️ for people who take a lot of screenshots.

</div>
