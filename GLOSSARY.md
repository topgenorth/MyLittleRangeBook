# MyLittleRangeBook

This glossary defines the language used to describe range-session records, firearms, and reloading recipes.

## Range Sessions

**Range session**:
A record of one visit to a shooting range, including its date, firearm, rounds fired, and optional range, ammunition, and notes.
_Avoid_: Range event

**Range-session creation event**:
An occurrence that records the creation of a range session and the channel through which it was entered.

**Creation source**:
The interface through which a range session was recorded, such as the graphical application or command line.

## Firearms

**Firearm status**:
Whether a firearm is in use: active or inactive. It does not affect the firearm's round count or whether its record can be changed.

**Active firearm**:
A firearm that is still being used.

**Inactive firearm**:
A firearm that is no longer being used because it was sold, is broken, or is simply not in use. It is never removed from the records and can become active again.
_Avoid_: Deleted, retired, archived

**Round count**:
The total rounds recorded for a firearm, from its range sessions and round-count adjustments.

**Round-count adjustment**:
A signed correction to a firearm's round count that is not a range session.

## Reloading

**Recipe**:
The components and measurements used to assemble ammunition for one cartridge. Its cartridge never changes.
_Avoid_: Load, load data

**Revision**:
A numbered state of a recipe, produced by changing its charge weight, case, or measurements. It belongs to the same recipe as the revisions before it.
_Avoid_: Edit, modification, child recipe, version

**Variant**:
A separate recipe forked from another by changing the projectile, powder, or primer to a different product.
_Avoid_: Fork, copy, child recipe

**Correction**:
A fix to a value that was recorded wrongly in a recipe's current revision. The load itself did not change, so it produces neither a revision nor a variant.
_Avoid_: Edit, revision

**Component product**:
A specific projectile, powder, or primer, identified by its make and model or type. A projectile's weight is part of its identity; its measured length is not.

**Firearm link**:
A record that a recipe is used in a firearm chambered in the same cartridge. It applies to the whole recipe, not to one revision.
_Avoid_: Association, assignment

**Mismatched link**:
A firearm link whose firearm is no longer chambered in the recipe's cartridge.

**Predicted velocity**:
A muzzle velocity that reloading software calculated for one revision of a recipe and a given barrel length.
_Avoid_: Theoretical velocity, estimated velocity

**Actual velocity**:
The average muzzle velocity measured when one revision of a recipe was shot in a firearm, with the conditions at the time if they are known.
_Avoid_: Real velocity, measured velocity

**Extreme spread**:
The difference between the fastest and slowest shots behind an actual velocity.
_Avoid_: Spread, ES

**Attachment**:
A file kept with a recipe, such as a group image or a file from reloading software. It belongs to one revision, or to the whole recipe.
_Avoid_: Document, asset, upload

**Load data file**:
A file from reloading software or a chronograph that the values of a recipe or velocity can be read from.
_Avoid_: Import file, load file

**Group image**:
A picture of the shots fired at a target with one revision of a recipe.
_Avoid_: Target photo, screenshot

**Charge weight**:
The amount of powder in one round. Changing it produces a revision, not a variant.
_Avoid_: Powder weight, load

**Archived recipe**:
A recipe that is no longer in use. It stays in the records, cannot be changed until it is restored, and can still be the origin of a variant.
_Avoid_: Deleted, retired, inactive

**COAL**:
Cartridge overall length: the length of a loaded round from the case head to the projectile tip.
_Avoid_: OAL, COL

**CBTO**:
Cartridge base to ogive: the length of a loaded round from the case head to a reference diameter on the projectile's ogive.

**Case capacity**:
The internal volume of a case, expressed as a weight of water or as a volume.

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
