# Changelog

## 1.3.1 · 2026-12-23

### More reliable scrolling captures

Glint now compares several parts of the page to work out how far it scrolled. This helps prevent early stops and missing rows when a sidebar changes or a search result lights up under the pointer. Fixed sidebars can now appear just once in the finished screenshot.

We tested this on GitHub search results in Firefox, including a 14,514-pixel capture. [Issue #4](https://github.com/caneabi/glint/issues/4)

### Windows download

This build is signed with a self-signed certificate named **Glint Local Development** and timestamped by DigiCert. Windows may still show an unknown publisher warning. You can check the download against `Glint.exe.sha256`. No certificate installation is required.

## 1.3.0 · 2026-12-23

### Three ways to capture an area

Your usual **Area** shortcut still follows your capture settings. In **Settings → Shortcuts**, you can now assign two more keys independently. Both start unassigned. [#5](https://github.com/caneabi/glint/issues/5)

- **Area → Clipboard** copies the selection immediately so you can paste it into another app.
- **Area → Editor** opens the selection for editing without showing a preview first.

### Updates inside Glint

Installed copies can now download updates from the Stable or Nightly channel. Click the update notification to start the download. Glint verifies the file, keeps a backup of your previous version and asks before restarting. Choose **Later** to keep working.

Use **Settings → Info** to check manually. Portable copies open the release page for a manual download.

### Languages

Glint ships in English. To use German or Russian, open **Settings → General → Language** and click the download icon beside **Deutsch** or **Русский**. The language changes immediately and works offline.

**Upgrading from 1.2.0?** If you used German, download it once after upgrading. **Auto** follows your Windows display language when the matching pack is installed. Missing translations fall back to English. OCR messages follow your Glint language, while Windows still handles text recognition.

### Capture and interface fixes

- Scrolling capture retries when two frames do not line up. If it still cannot find a reliable match, Glint warns you that the screenshot may be incomplete. [#4](https://github.com/caneabi/glint/issues/4)
- Fixed a problem that could turn captures of Glint’s own windows white.
- Settings pages stay aligned when a scrollbar appears. Switching tabs draws the new page and its controls together to reduce flicker.
- Translucent windows redraw faster and use Windows 11 corner rounding. Vector icons take up less space in the executable without losing detail.
