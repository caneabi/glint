# Changelog

## Nightly · Unreleased

Scrolling capture now checks multiple parts of the page for matching content. Fixed sidebars now appear once instead of repeating down the screenshot. Changing sidebars and highlighted search results are less likely to cut a capture short or cause missing rows. [#4](https://github.com/caneabi/glint/issues/4)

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
