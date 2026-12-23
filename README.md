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
  <img src="https://img.shields.io/badge/EXE-~370%20KB-555b68" alt="EXE size around 370 KB">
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
| **Capture** | Grab an area, a window or the full screen. Set a delay or stitch a scrolling page into one image. Freeze the screen and fine-tune the selection with the arrow keys. |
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

For the changes described here, use the [nightly build](https://github.com/caneabi/glint/releases/tag/nightly) once published. The stable release may have different features.

1. Download `Glint.exe` from the [latest stable release](https://github.com/caneabi/glint/releases/latest).
2. Run it from any folder or choose to install it on first launch. The executable is unsigned, so Windows SmartScreen may show a warning.
3. Open **Settings → General** to choose your language and update channel.
4. Optionally, assign **Area → Clipboard** and **Area → Editor** in **Settings → Shortcuts** to bypass your usual capture setting for a single screenshot.

The [nightly build](https://github.com/caneabi/glint/releases/tag/nightly) includes work in progress and may be unstable. Automatic checks only notify you. Click the update notice to download the new version. Installed copies verify the download against GitHub’s SHA-256 digest and ask before restarting. If you run Glint outside its installation folder, the notice opens the release page for a manual download.

## Languages

Glint ships in **English**. For **Deutsch** or **Русский**, open **Settings → General → Language** and click the download icon next to the language. Glint downloads only that pack from GitHub, switches immediately and keeps it for offline use.

**Auto** follows your Windows display language using installed packs only. Missing translations fall back to English. For offline installation, copy a [language file](languages) to `%APPDATA%\Glint\Languages` and restart Glint.

<details>
<summary><strong>Add a translation</strong></summary>

1. Copy [languages/en.json](languages/en.json) into `%APPDATA%\Glint\Languages\`. Create the folder if needed.
2. Rename the file using a Windows culture name, such as `fr.json` or `pt-BR.json`.
3. Translate the values only. Keep spacing and placeholders such as `{0}`.
4. Save as UTF-8, restart Glint and select the language in **Settings → General**.

To contribute a pack, add the JSON file to the repository’s [languages](languages) folder. Each build lists the available languages by filename. Only English is included in the executable.

</details>

## Development

<details>
<summary><strong>Build, test and release</strong></summary>

On Windows, install the [.NET SDK](https://dotnet.microsoft.com/download). Glint targets .NET Framework 4.8.

```powershell
./build.ps1
dotnet build -c Checks
./bin/Checks/net48/Glint.Checks.exe
```

New work goes to `nightly`. CI checks for changes daily and publishes a new build when needed. For a stable release, merge into `main` and push a tag such as `v1.3.0`.

</details>

## Credits

Icons by [Lucide](https://lucide.dev) · [Third-party notices](THIRD-PARTY-NOTICES)<br>
Chart by [Our World in Data](https://ourworldindata.org/grapher/share-electricity-renewables) · [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)
