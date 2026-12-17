### Fix all Dapper.AOT errors by deleting all bin &amp; and obj directories:

* Powershell &mdash;
  `Get-ChildItem . -include bin,obj -Recurse | ForEach-Object { Remove-Item $_.FullName -Force -Recurse }`
* Bash/Zsh &mdash; `find . -type d -name "bin" -exec rm -rf {} + 2>/dev/null || del /s /q bin` and then
  `find . -type d -name "obj" -exec rm -rf {} + 2>/dev/null || del /s /q obj`

### Range session storage

The legacy `simple_range_sessions` table is intentionally retained. The application currently uses event streams and Fisher snapshots for range sessions, but the table may contain historical data and is preserved by the schema migration. Do not remove it without first reconciling its data and adding a forward-only migration.
