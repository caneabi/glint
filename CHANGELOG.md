# Changelog

## Nightly

### Language packs now update with Glint

When you update Glint, your installed language packs now refresh in the background. Your custom translations stay in place, and Glint skips languages you haven't installed.

If you're offline, Glint keeps using your current translations and tries again the next time it starts. To fill in missing labels sooner, click the download icon next to your language in **Settings → General → Language**.

### Save and copy screenshots in one step

Want to paste a screenshot into a chat and keep a file too? In **Settings → Capture**, turn on **Save automatically**, **Copy to clipboard automatically**, or both. Glint saves and copies the original screenshot before you make any edits.

Choose **Preview** or **Editor** to keep working, or **No window** to skip both. If you used **Copy** before, your screenshots still go straight to the clipboard without opening a window.

- **Area → Clipboard** only copies. **Area → Editor** only opens the editor. Both shortcuts skip your automatic actions for that screenshot.
- If one action fails, Glint still tries the other enabled action and keeps the screenshot open so you can retry.

### Record your screen

Right-click Glint in the tray and choose **Record screen**, or press **R** while selecting a screenshot. Click a window or drag over the area you want to show. Pause while you get the next step ready, then click **Stop** to save an MP4. Click the notification to find it in File Explorer. Thanks to Wind092 for the suggestion in [#4](https://github.com/caneabi/glint/issues/4).

- **Record one window.** Other windows can cover it without appearing in the video. Resize it and the picture fits the original frame. Minimize it and Glint holds the last picture while audio continues. Closing the window saves the clip, even while paused.
- **Choose what people hear.** System audio and the microphone start off. Right-click either button to pick devices and adjust levels. With several sources, you get a mix for playback and separate tracks for editing. System audio includes everything playing on the selected outputs, including Glint’s own sounds if you leave them on.
- **Set up shortcuts.** In **Settings → Shortcuts**, assign keys for the screen under the pointer, the active window or a selected area. Press the same shortcut again to stop. In **Screen recording**, choose 15 or 30 fps and whether to show the pointer.

### Lower memory use

Glint now converts video frames on the GPU where supported. When you close the last window and your work is saved, the recording and editing tools exit. The tray icon and shortcuts stay available. Everything still ships in one EXE.

### Smaller changes

- The recording controls and screenshot preview adjust to the scale of the display you’re using.
- The language and audio menus have a more compact layout. Right-clicking a switch no longer changes it.
- If Windows interrupts capture after recording has started, Glint tries to save the playable part of the clip.

### Scroll at your own pace

If a page takes a moment to load more results, you can now wait for it. Choose **Manual** in **Settings → Capture → Scrolling capture**, select an area and scroll down in small steps. Press **Esc** to finish. Automatic scrolling is still the default.

A thin red outline stays around your selection in both modes. It won't appear in the screenshot. Glint also stops at the height you set, even if the last scroll would take you past it. Thanks to Wind092 for [suggesting manual scrolling and the outline](https://github.com/caneabi/glint/issues/4#issuecomment-8034049092).

### Portable updates

You can now update a portable copy from inside Glint. Click the notification to download the update and choose when to restart. Glint keeps your folder and filename, even if you renamed the EXE. If Windows can't start the new copy, Glint restores the previous one.

**Coming from portable v1.3.1?** Replace the EXE manually once to get the new updater. If your folder is read-only, Glint will still offer a download link.

### Other fixes

- Glint waits for large screenshots to finish saving or copying before reporting success. If a save or upload fails, the preview stays open so you can try again.
- Changing an upload shortcut leaves your other shortcuts alone. Glint warns you if another app already uses the new shortcut.
- Test uploads no longer advance the screenshot counter. Import errors no longer write the contents of a ShareX file to the log.
- The color picker samples the right pixel at the edges of a frozen screen. Exporting without a backdrop uses less memory.
- Opening a portable copy leaves your installed copy alone. Switching update channels refreshes the version shown in Settings.
- Glint only cleans up temporary folders from its own inactive sessions.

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
