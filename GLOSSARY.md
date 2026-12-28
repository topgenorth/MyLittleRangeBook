# MyLittleRangeBook

This glossary defines the language used to describe range-session records and how they are entered.

## Range Sessions

**Range session**:
A record of one visit to a shooting range, including its date, firearm, rounds fired, and optional range, ammunition, and notes.
_Avoid_: Range event

**Range-session creation event**:
An occurrence that records the creation of a range session and the channel through which it was entered.

**Creation source**:
The interface through which a range session was recorded, such as the graphical application or command line.

## Firearms

**Round count**:
The total rounds recorded for a firearm, from its range sessions and round-count adjustments.

**Round-count adjustment**:
A signed correction to a firearm's round count that is not a range session.

## Identity

**MLRB ID**:
A single identity for an MLRB record across the application and connected systems, with human-readable and integration-compatible representations.

## Google Sheets Sync

**Workbook**:
The Google Sheets document that range sessions are synchronized with.
_Avoid_: Spreadsheet, sheet

**OAuth client**:
The identity MyLittleRangeBook presents to Google, issued by a Google Cloud project.
_Avoid_: Credentials, client secrets file

**Google sign-in**:
A person's revocable permission for MyLittleRangeBook to access their Google Sheets.
_Avoid_: Credentials, token, connection
