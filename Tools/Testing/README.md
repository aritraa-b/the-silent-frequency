# Automated playtests

Scripts that play The Silent Frequency in a real build, so a change can be checked from the title screen to the credits
without playing by hand.

| Script | What it does |
| --- | --- |
| `Runtime/TSF_FullRun.cs` | The whole game: title screen, NEW GAME, Chapter 1, Chapter 2, Chapter 3, credits, back to the title. It presses real keys (held keys for the cranks and the phase console) and walks the player's own body through the hard parts (the control room, the basement stairs, the north door). About 80 checks. |
| `Runtime/TSF_C3Test.cs` | Chapter 3 on its own, with extra checks on the Choir's hearing and the finale hunt. |
| `Runtime/TSF_AutoTour.cs` | A tour of every chapter that saves screenshots at fixed points, for checking lighting and art. |
| `Editor/TSF_TourBuild.cs` | Builds a test player with these scripts in it. |
| `Editor/TSF_FinalBuild.cs` | Release builds from the command line (macOS and Windows). |

## How to run them

The test scripts must never ship in the game, so they live outside `Assets/` and are used in a **separate copy** of the
project:

1. Copy the project to another folder (leave out `Library/` and `Builds/`).
2. Copy `Runtime/*.cs` into the copy's `Assets/Scripts/Test/` and `Editor/*.cs` into its `Assets/Editor/`.
3. Build it with `TSF_TourBuild.Build` (Unity in batch mode, `-executeMethod TSF.Editor.TSF_TourBuild.Build`; the
   `TSF_TOURBUILD` environment variable sets the output path).
4. Run the built game with `-tsfFull <folder>` (whole game), `-tsfC3 <folder>` (Chapter 3) or `-tsfTour <folder>`
   (screenshot tour). Each writes `report.txt` (every check, PASS or FAIL) and screenshots into that folder.

A full run leaves the player's saved progress exactly as it found it.
