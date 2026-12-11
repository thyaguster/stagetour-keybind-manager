# Stage Tour Keybind Manager

A **BepInEx 6 (IL2CPP)** plugin for **Stage Tour** that adds a full in-game keybind manager (`F9`), startup intro/splash skipping, multi-profile configs, and experimental fret/lane customization.

> Also includes a standalone Windows external remapper (`StageTourRemapper.exe`) in the root folder as an optional zero-mod fallback.

---

## Features

- **In-Game Keybind Manager (`F9`):**
  - Rebind **5-Fret Guitar**, **4-Lane Drums**, **5-Lane Pad**, **4-Lane Pad**, **Vocals**, and **Menu** actions natively inside `Unity.InputSystem`.
  - **Multi-Device Support:** Works with **Keyboard**, **XInput**, **DirectInput / HID**, **Santroller guitars**, **PlasticBand** instruments, and **USB MIDI** devices (with analog jitter filtering so resting whammy/tilt axes don't misfire during rebinding).
  - **Guitar → Menu Auto-Mirror:** Rebinding `Green`–`Orange`, `StrumUp`, or `StrumDown` in `5-Fret Guitar` automatically mirrors to `Menu` unless you customize `Menu` separately.
  - **Auto-Save & Persistent Profiles:** Saves GUID-free overrides per player across restarts, with 3 switchable profiles (`Default`, `Profile2`, `Profile3`) in `BepInEx/config/StageTourKeybinds/`.
  - **Polished UI:** Human-readable key/button names, `(alternative)` markers, and color-coded lane badges.
- **No-Intros & Skip Splash:**
  - **Skip Intros (`ON` by default):** Skips startup logo videos straight to the splash/menu.
  - **Skip Splash (`OFF` by default):** Skips the "Press any button" screen straight to the Main Menu.
  - Both can be toggled live in the bottom-right of the `F9` overlay or in `BepInEx/config/com.tiago.stagetour.keybinds.cfg`.
- **Experimental Tab (`[EXPERIMENTAL]`):**
  - Swap custom fret button meshes (`YARG Rect`, `YARG Circ`, `YARG AF`) with press/hit/sustain glow animations, or customize **Lane Colors** (`Green`–`Orange`, `Purple`).

---

## Screenshots

<!-- Add your screenshots in docs/ or drag-and-drop into the GitHub Release / README -->
- `F9` Keybind Manager (5-Fret Guitar / Keyboard / Guitar Hero Les Paul)
- No-Intros / Experimental Fret Styles

---

## Installation

1. Install **BepInEx 6 (IL2CPP) `win-x64`** (tested with `6.0.0-be.793+dbc82f0` from [builds.bepinex.dev](https://builds.bepinex.dev/projects/bepinex_be)) into your `STAGE TOUR` game folder (where `StageTour.exe` is located).
   - If you already use **Encore** (`stagetour-encore`), BepInEx 6 is already installed.
2. Download `StageTourKeybindManager-v1.0.0.zip` from **Releases** and extract it into your `STAGE TOUR` folder so `StageTourKeybinds.dll` and `FretMeshes/` end up in:
   ```
   STAGE TOUR/BepInEx/plugins/StageTourKeybinds/
   ```
3. Launch `StageTour.exe` and press **`F9`** in-game to open the Keybind Manager.

---

## Building from Source

```powershell
# Set GameDir if Stage Tour is not in D:\Jogos\STAGE.TOUR
dotnet build StageTourKeybindsPlugin\StageTourKeybinds.csproj -c Release -p:GameDir="D:\Jogos\STAGE.TOUR"
```

To package a release zip:

```powershell
powershell -ExecutionPolicy Bypass -File StageTourKeybindsPlugin\package.ps1 -GameDir "D:\Jogos\STAGE.TOUR"
```
