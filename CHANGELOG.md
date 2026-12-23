# Changelog

## Nightly · Unreleased

### Choose what happens after an area capture

In **Settings → Shortcuts**, assign **Area → Clipboard** to copy a selection immediately or **Area → Editor** to start editing it. Both shortcuts start unassigned. Your existing **Area** shortcut still follows your usual capture settings. [#5](https://github.com/caneabi/glint/issues/5)

### Update from Glint

When you check for updates in Settings → Info, Glint now shows a message while it contacts GitHub.

Click an update notification to download the latest build from your selected channel. Glint checks the download and asks before restarting, so you can save your work first. Installed copies keep the previous version as a backup. Portable copies still open the GitHub release page.

### Choose your language

Glint now ships in English. To use German or Russian, open **Settings → General → Language** and click the download icon next to **Deutsch** or **Русский**. A spinner shows progress and a checkmark confirms the switch. Once downloaded, the translation works offline.

If you used German in an earlier build, download it once after upgrading. **Auto** follows your Windows display language when the matching pack is installed. Missing translations appear in English.

The language setting now covers text recognition messages too. Glint still uses Windows OCR, so changing the interface language leaves your Windows recognition languages alone.

### Capture long pages

Scrolling capture retries when it cannot line up two screenshots. If Glint still cannot find a reliable match, it warns you that the capture may be incomplete. This helps you spot missing content before sharing a screenshot. See [issue #4](https://github.com/caneabi/glint/issues/4).

### Settings and app size

- Switching settings tabs now draws the new page and its controls together to reduce flicker.
- Settings stay aligned as you switch between short and long pages. The scrollbar matches the theme and leaves the content in place.
- Glint compresses its vector icons when built. They retain the same detail at every display scale.
