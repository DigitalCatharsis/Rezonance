# REZONANCE - project independence

- run at (UTC): 2026-11-10 10:45:31
- project root: E:/Study/Unity/Rezonance

## Verdict

PASS - the project reads nothing outside itself.

## What the project carries

- ok act source: Source/Resonance_ACT_1_Readable_V9.md (940 KiB)
- ok staging document: Docs/Resonance_ACT_1_UNITY_V1.json (15427 KiB)
- ok smoke expectations: Docs/_smoke_emotion_expect.tsv (37 KiB)
- ok art estimate: Docs/ART_GAP_V2.md (25 KiB)
- ok offline contour root: Tools/paths.cjs (5 KiB)
- ok imported act: Assets/Rezonance/Resources/Rezonance/data/act1.json (4973 KiB)
- ok voice bank: Assets/Rezonance/Resources/Rezonance/audio/voice (12574 KiB)
- ok sample pack for the bake: SamplePack (25014 KiB)

## Allowed reach outside

- authoring folder: (unset) (sync menu only)
- sample pack override: (unset) - the voice lab bakes from SamplePack/ inside the project (voice lab only)
- Windows font folder (TMP font generator) and the Unity editor install (compile check) are machine facts, not project inputs.
- with the authoring folder unset, the sync menu guesses the desk folder on the desktop and stops if it is not there. Nothing else - not the import, not the build, not the running game - looks outside the project.

## Sources scanned

- 70 .cs files under Assets/Rezonance
