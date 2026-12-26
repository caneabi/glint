<p align="center">
  <img src="assets/glint-256.png" width="84" alt="">
</p>
<h1 align="center">Glint</h1>
<p align="center">
  <strong>Glint is a lightweight, native screenshot tool for Windows.</strong><br>
  Capture, annotate, pin and share screenshots. The editor, text recognition (OCR),<br>
  color picker and screen ruler fit in a single portable executable.
</p>

<p align="center">
  <a href="https://github.com/caneabi/glint/releases/latest"><img src="https://img.shields.io/github/v/release/caneabi/glint?label=stable&amp;color=2563eb" alt="Latest stable version"></a>
  <a href="https://github.com/caneabi/glint/releases"><img src="https://img.shields.io/github/downloads/caneabi/glint/total?color=16866b" alt="Total downloads"></a>
  <img src="https://img.shields.io/badge/Windows-x64-2563eb" alt="Windows x64">
  <a href="https://github.com/caneabi/glint/releases/latest"><img src="https://img.badgesize.io/https://github.com/caneabi/glint/releases/latest/download/Glint.exe?label=EXE&amp;color=555b68" alt="Size of the latest stable Glint.exe"></a>
</p>

<p align="center">
  <a href="https://github.com/caneabi/glint/releases/latest/download/Glint.exe"><img src="https://img.shields.io/badge/Download_for_Windows-2563eb?style=for-the-badge" alt="Download Glint.exe for Windows"></a><br>
  <a href="CHANGELOG.md">Changelog</a> &nbsp; · &nbsp; <a href="https://github.com/caneabi/glint/releases/latest">Release notes</a> &nbsp; · &nbsp; <a href="https://github.com/caneabi/glint/releases/tag/nightly">Nightly build</a>
</p>

<p align="center">
  <a href="docs/editor.png"><img src="docs/editor.png" width="100%" alt="Glint editor with annotations on a renewable electricity chart"></a>
</p>

## Features

Press <kbd>Print Screen</kbd> and drag to capture an area. Copy it straight to the clipboard, open the editor or keep a floating preview you can drag into another app.

| Tool | How it works |
| --- | --- |
| **Capture** | Grab an area, a window or the full screen. Set a delay, freeze the screen or fine-tune the selection with the arrow keys. |
| **Scrolling capture** | Select an area and Glint scrolls for you. To scroll at your own pace, choose **Settings → Capture → Scrolling capture → Manual**. Scroll down in overlapping steps, pause whenever you like and press <kbd>Esc</kbd> to finish. |
| **Annotate** | Add arrows, text, numbered steps and highlights. Magnify details, blur or pixelate an area, crop the image or add a backdrop. Hold <kbd>Shift</kbd> for straight lines. |
| **Pin & copy** | Keep a reference above other windows or copy text from a screenshot using Windows OCR. |
| **Pick colors** | Press <kbd>Tab</kbd> while selecting to sample a color. Drag to extract a palette, check WCAG and APCA contrast, or copy HEX, RGB, HSL, HSB and OKLCH values. |
| **Measure** | Press <kbd>M</kbd> while selecting. Hover to measure the distance to the next edge or drag to measure an area. |
| **Save & share** | Save PNG, JPEG or lossless WebP. Upload to Zipline, Cloudflare R2, S3, Discord webhooks or a custom endpoint. Import ShareX `.sxcu` files and assign a shortcut per destination. |

## Screenshots

<table>
  <tr>
    <td width="49%" align="center" valign="top">
      <a href="docs/floating.png"><img src="docs/floating.png" width="100%" alt="Floating screenshot preview with quick actions"></a><br>
      <strong>Floating preview</strong><br><br>
      <a href="docs/settings.png"><img src="docs/settings.png" width="100%" alt="Glint settings window"></a><br>
      <strong>Settings</strong>
    </td>
    <td width="51%" align="center" valign="top">
      <a href="docs/color.png"><img src="docs/color.png" width="100%" alt="Color picker with contrast scores, color formats, palette and history"></a><br>
      <strong>Color picker &amp; contrast</strong>
    </td>
  </tr>
</table>

## Installation

1. Download `Glint.exe` from the [latest stable release](https://github.com/caneabi/glint/releases/latest).
2. Run it from any folder or choose to install it on first launch. Windows may show a SmartScreen warning. See the release notes for signing details and verify the download using the supplied SHA-256 checksum.
3. Open **Settings → General** to choose your language and update channel.
4. Optionally, assign **Area → Clipboard** and **Area → Editor** in **Settings → Shortcuts** to bypass your usual capture setting for a single screenshot.

Automatic checks only notify you. Click the notice to download an update, then choose **Restart now** or **Later**. Glint checks the SHA-256 digest and version before asking. Stable updates must also match Glint’s signing certificate. The [nightly build](https://github.com/caneabi/glint/releases/tag/nightly) is experimental and may be unsigned.

Portable updates keep your folder and filename, even if you renamed the EXE. Glint saves a backup next to it and restores that copy if Windows cannot start the update. If the file cannot be replaced, click the notification to download manually. To install a portable copy, choose **Settings → Info → Setup**.

If you're using portable v1.3.1, follow the update link and replace your EXE manually once. That version opens the download page. Later versions can update in place.

## Languages

Glint ships in **English**. For **Deutsch** or **Русский**, open **Settings → General → Language** and click the download icon next to the language. Glint downloads only that pack from GitHub, switches immediately and keeps it for offline use.

**Auto** follows your Windows display language using installed packs only. Missing translations fall back to English. For offline installation, copy a [language file](languages) to `%APPDATA%\Glint\Languages` and restart Glint.

<details>
<summary><strong>Add a translation</strong></summary>

1. Copy [languages/en.json](languages/en.json) into `%APPDATA%\Glint\Languages\`. Create the folder if needed.
2. Rename the file using a Windows culture name, such as `fr.json` or `pt-BR.json`.
3. Translate the values only. Keep spacing and placeholders such as `{0}`.
4. Save as UTF-8, restart Glint and select the language in **Settings → General**.

To contribute a pack, add the JSON file to the [languages](languages) folder in your fork and [open a pull request](#for-developers). Glint lists languages by filename. Only English is included in the executable.

</details>

## For developers

1. [Fork Glint](https://github.com/caneabi/glint/fork) and clone your fork.
2. Create a branch from [`caneabi/glint:nightly`](https://github.com/caneabi/glint/tree/nightly).
3. Make your changes and run `./build.ps1 -Test` on Windows with the [.NET SDK](https://dotnet.microsoft.com/download) installed.
4. Push your branch to your fork and open a pull request against **`caneabi/glint:nightly`**. Describe what changed and how you tested it. A screenshot helps with UI changes.

The maintainer reviews and merges pull requests, then handles signing and releases.

<details>
<summary><strong>Local setup and build options</strong></summary>

Run these commands in your clone, even if your fork only has `main`. The full branch name avoids picking up the `nightly` release tag.

```powershell
git fetch https://github.com/caneabi/glint.git refs/heads/nightly
git switch -c my-change FETCH_HEAD
```

Glint targets .NET Framework 4.8. Run `./build.ps1` to build `Glint.exe` in the repository root. Add `-Test` to run the regression suite in [checks](checks).

For new UI text, use `L.T("…")` with the English label and add the same key to the [language files](languages).

Release, Checks and Test builds compress English labels and embed the capture, editor and upload code in a .NET module inside the EXE. Use `dotnet build -c Debug` to debug the original source directly.

</details>

## Credits

Icons by [Lucide](https://lucide.dev) · [Third-party notices](THIRD-PARTY-NOTICES)<br>
Chart by [Our World in Data](https://ourworldindata.org/grapher/share-electricity-renewables) · [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)
