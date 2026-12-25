# Implementation Plan

## Overview

Release prep for Tapdeck v1.0.0. Tasks run strictly in order. The user's rules: no push, no history rewrite without asking, build and test once, short report.

## Task Dependency Graph

```json
{
  "waves": [
    { "id": 0, "tasks": ["1"] },
    { "id": 1, "tasks": ["2"] },
    { "id": 2, "tasks": ["3"] },
    { "id": 3, "tasks": ["4"] },
    { "id": 4, "tasks": ["5"] },
    { "id": 5, "tasks": ["6"] },
    { "id": 6, "tasks": ["7"] }
  ]
}
```

## Tasks

- [x] 1. Commit the current working-tree changes
  - Run git status first. Stage specific files by name. Do not stage personal files (songs, profile .json files, files containing local paths) or build output (bin, obj). Report anything skipped
  - Commit with a clear message. Do not push
  - _Requirements: release prep step 1_

- [x] 2. Place the icon, README and license files
  - Look for tapdeck.ico, tapdeck.svg, README.md and LICENSE in the user's Downloads folder (C:\Users\ImZ\Downloads)
  - Move the icons to src/Tapdeck.App and README.md and LICENSE to the repo root
  - For any missing file, create it. Icon: a #111114 rounded square with a 2x2 grid of rounded pads, top-right #6C8CFF, the other three #2C2C34, as an SVG and a multi-size .ico (16, 24, 32, 48, 64, 128, 256). License: MIT, copyright holder "Jo", current year. Generate the icon with a temporary script outside the repo and delete it afterwards
  - _Requirements: release prep step 2_

- [x] 3. Set ApplicationIcon in Tapdeck.App.csproj
  - Point `ApplicationIcon` at tapdeck.ico in src/Tapdeck.App. Make sure the file is a valid icon so the build accepts it
  - _Requirements: release prep step 3_

- [x] 4. Check the README claims against the code
  - Verify every concrete claim in README.md (features, supported file types, hotkey rules, default window size, requirements, build and run instructions, version of .NET and NAudio, how the cable and monitor outputs work, the settings location) against the source. Fix anything wrong or unverifiable with the smallest wording change
  - _Requirements: release prep step 4_

- [x] 5. Check git history for personal files
  - Search all of git history (all branches) for audio files (.wav .mp3 .flac), profile .json files, and strings with local paths such as C:\Users or the user name. Report file, commit and what it is
  - Report only. Do not rewrite history, and do not delete anything
  - _Requirements: release prep step 5_

- [x] 6. Build and test once, then commit
  - Run dotnet build once (0 warnings, 0 errors) and dotnet test once for the whole solution. Rerun only what fails. Then commit the release-prep changes with specific files staged. Do not push
  - _Requirements: release prep step 6_

- [x] 7. Publish and zip
  - Publish src/Tapdeck.App self-contained for win-x64, Release, to D:\Tapdeck-release (clean the folder first if it exists). Zip its contents to D:\Tapdeck-v1.0.0-win-x64.zip, replacing an old zip if present. Report the zip size
  - _Requirements: release prep step 7_

## Notes

- Do not push. Do not rewrite history.