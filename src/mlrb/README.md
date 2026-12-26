### Supported builds

For now, GitHub Actions builds, tests, and publishes only the Windows (`win-x64`) GUI and CLI. The Linux and macOS builds are temporarily disabled, not removed.

To re-enable a platform, edit `.github/workflows/build-simplerangelog.yml` at the repository root:

1. In the `build` job, under `strategy.matrix.include`, uncomment all three lines (`platform`, `os`, and `rid`) for the platform you want. Keep them aligned with the `windows` entry:

   ```yaml
   - platform: linux
     os: ubuntu-22.04
     rid: linux-x64
   - platform: macos
     os: macos-latest
     rid: osx-x64
   ```

2. In the `release` job, increase `EXPECTED_ARCHIVES` by 2 for each platform you enable (one CLI archive and one GUI archive): use `4` for Windows plus one other platform, or `6` for all three. If this number is wrong, tagged releases fail.
3. Commit and push the change, then check that the new platform's `build` job passes before you push a release tag.

The packaging steps for both platforms are still in the workflow, so nothing else needs to change.

### Fix all Dapper.AOT errors by deleting all bin &amp; and obj directories:

* Powershell &mdash;
  `Get-ChildItem . -include bin,obj -Recurse | ForEach-Object { Remove-Item $_.FullName -Force -Recurse }`
* Bash/Zsh &mdash; `find . -type d -name "bin" -exec rm -rf {} + 2>/dev/null || del /s /q bin` and then
  `find . -type d -name "obj" -exec rm -rf {} + 2>/dev/null || del /s /q obj`

### Cartridge reference catalog

The versioned, embedded cartridge reference catalog is `MyLittleRangeBook/Cartridges/Reference/cartridge-catalog.v1.json`. Add one entry per distinct cartridge identity, not one entry per spelling or source. Keep `version` at `1` when adding entries that use this schema; increment it only when the catalog format changes.

Example shape (all names, revisions, class, diameter, URL, and ID below are placeholders, not verified cartridge reference data):

```json
{
  "version": 1,
  "entries": [
    {
      "id": "0193a2aa-2250-7000-8000-000000000001",
      "sources": [
        {
          "source": "Saami",
          "designation": "Example designation",
          "fullName": "Example full name",
          "revision": "Example revision",
          "sourceUrl": "https://example.org/standard",
          "status": "Current",
          "technicalClass": "Example class",
          "projectileDiameter": {
            "value": 0.357,
            "unit": "Inch"
          }
        }
      ],
      "aliases": [
        {
          "name": "Example former designation",
          "kind": "Historical",
          "source": "Saami",
          "sourceRevision": "Earlier example revision"
        }
      ],
      "useTags": ["Handgun", "Rifle"]
    }
  ]
}
```

Populate entries using these rules:

- `id` must be a unique, stable UUIDv7-backed `MlrbId`. Keep it unchanged when names or source data change; do not reuse the example ID.
- `sources` must contain at least one source designation. For `Saami` or `Cip`, include the exact `designation`, `revision`, absolute `sourceUrl`, and `status` (`Current` or `Historical`). An independently authored or redistribution-cleared names-only source may use `UserProvided` with `status: "Unverified"`; its `sourceUrl` may be omitted and it must not be presented as an official SAAMI/C.I.P. entry. `fullName`, `technicalClass`, and `projectileDiameter` are optional. An entry can include both authorities, but only one revision per source at a time.
- `projectileDiameter` is optional and belongs to that source and revision. Store one positive `value` with its original `unit` (`Inch` or `Millimeter`); the other unit can be calculated for display.
- `aliases` are optional alternate names for the same cartridge identity. `kind` is `Official`, `Abbreviation`, `Historical`, `Common`, or `User`. For source-backed aliases, provide both `source` and `sourceRevision`, or neither; `Historical` aliases require both. Keep superseded official names as historical aliases rather than replacing them.
- `useTags` are optional, distinct values from `Handgun`, `Rifle`, and `Shotgun`. They describe known use, not firearm compatibility or safety. Keep each authority's technical class in its source's `technicalClass` field.
- The display name is selected from the SAAMI `fullName` when present; otherwise the C.I.P. `designation` is preferred, followed by the SAAMI and then `UserProvided` `designation`.

Use the latest available source revisions and retain the source link and revision for verification. A cartridge remains current overall if either authority lists it as current; preserve a delisted identity and mark its source status historical. Do not copy substantial SAAMI- or C.I.P.-derived material into the embedded catalog until redistribution rights are cleared; attribution alone does not establish permission. Independently authored, redistribution-cleared names may be included as `UserProvided`/`Unverified`, but this is not an official approval or current-status claim. The MIT-licensed Ammolytics dataset is an incomplete discovery aid, not an authority for source revision or status.

### Range session storage

The legacy `simple_range_sessions` table is intentionally retained. The application currently uses event streams and Fisher snapshots for range sessions, but the table may contain historical data and is preserved by the schema migration. Do not remove it without first reconciling its data and adding a forward-only migration.

### Sync range sessions with Google Sheets

The CLI can sync range sessions with an existing Google Sheets workbook. Each event year uses a four-digit worksheet tab (for example, `2026`), with the same columns as the CSV export. Missing year tabs are created automatically; non-empty tabs with a different header are left untouched and cause sync to stop.

Before using the command:

1. In the [Google Cloud Console](https://console.cloud.google.com/), select or create a project.
2. Enable the Google Sheets API for that project. Open **APIs & Services > Library**, search for **Google Sheets API**, and select **Enable**.
3. Configure the OAuth consent screen in **Google Auth Platform**. Set up the app details under **Branding**. Under **Audience**, choose **External** for a personal Google account (or **Internal** if access is limited to your Google Workspace organization). If the app is in testing, add the Google account you will use to sync under **Test users**.
4. In **Google Auth Platform > Clients**, select **Create Client**, choose **Desktop app** as the application type, and create the client. Download the JSON file for that client; this is the OAuth client secrets file. See Google's [credential creation guide](https://developers.google.com/workspace/guides/create-credentials) for details.
5. Keep the downloaded JSON file outside the repository, then configure the workbook URL (or spreadsheet ID) and the file's path:

   ```text
   mlrb config set google-sheets <workbook-url-or-id> <oauth-client-secrets-file>
   ```

6. Run the sync command. The first run opens Google sign-in; the refresh token is stored in the operating system's credential store when available. If your OAuth app remains in testing, Google expires test-user authorizations after seven days, so you may need to sign in again; see [Manage app audience](https://support.google.com/cloud/answer/15549945).

   ```text
   mlrb rangesessions sync-google-sheets
   ```

The sync checks existing IDs before writing. A matched row whose session data differs from the app stops the whole sync; correct the sheet row to match the app and retry. New sheet rows are imported using the CSV import rules and receive `Id` and `mlrb_event_id` values from the app. Invalid, duplicate-ID, or ambiguous rows are skipped and reported as an incomplete sync. Rows deleted in Sheets do not delete app events and are restored on a later sync; sessions deleted in the app are removed from Sheets. If an event import succeeds but Google cannot save its ID back, retrying may create a duplicate, so review the error before rerunning.

Google sync also includes round-count adjustment events created by negative `RoundsFired` rows; the existing CSV exporter remains limited to range sessions.
