# Stage Tour Keybind Manager

An in-game **BepInEx 6 (IL2CPP)** mod for **Stage Tour** that adds full **Keybind Remapping (`F9`)**, **No-Intros / Skip Splash**, **3 persistent profiles**, and **experimental fret customization**.

---

## Installation

### Option A — First time installing a mod (All-in-One)
1. Download **`StageTourKeybindManager-v1.0.0-WithBepInEx.zip`** from [**Releases**](../../releases/latest).
2. Extract the zip anywhere (e.g. your Downloads folder).
3. Double-click **`Install.bat`** — it will automatically find your Steam `STAGE TOUR` folder (or let you paste a custom folder).
   - *(Manual install: copy the contents of the `game/` folder into your `STAGE TOUR` folder where `StageTour.exe` is.)*
4. Launch `StageTour.exe`.
   - **First launch only:** A console window will appear for 2–5 minutes while BepInEx sets up (needs internet). This only happens once.
5. Once in the game, press **`F9`** to open the Keybind Manager.

### Option B — You already have Encore / BepInEx 6 installed
1. Download **`StageTourKeybindManager-v1.0.0.zip`** (Plugin Only) from [**Releases**](../../releases/latest).
2. Extract the zip and double-click **`Install.bat`** (or copy `game/BepInEx/` into your `STAGE TOUR` folder).
3. Launch the game and press **`F9`**.

To uninstall later, run **`Uninstall.bat`**.

---

## Features

- **In-Game Keybind Manager (`F9`):**
  - Rebind **5-Fret Guitar**, **4-Lane Drums**, **5-Lane Pad**, **4-Lane Pad**, **Vocals**, and **Menu** actions natively.
  - **Multi-Device Support:** Works with **Keyboard**, **XInput**, **DirectInput / HID**, **Santroller guitars**, **PlasticBand** instruments, and **USB MIDI** devices (with analog jitter filtering for whammy/tilt axes).
  - **Guitar → Menu Auto-Mirror:** Rebinding `Green`–`Orange`, `StrumUp`, or `StrumDown` in `5-Fret Guitar` automatically mirrors to `Menu` unless you customize `Menu` separately.
  - **Auto-Save & Persistent Profiles:** Saves overrides per player across restarts, with 3 switchable profiles (`Default`, `Profile2`, `Profile3`) in `BepInEx/config/StageTourKeybinds/`.
  - **Polished UI:** Clean input names, `(alternative)` markers, and color-coded lane badges.
- **No-Intros & Skip Splash:**
  - **Skip Intros (`ON` by default):** Skips startup logo videos.
  - **Skip Splash (`OFF` by default):** Skips the "Press any button" screen straight to the Main Menu.
  - Toggle both anytime in the bottom-right of the `F9` overlay (or in `BepInEx/config/com.thyaguster.stagetour.keybinds.cfg`).
- **Experimental Tab (`[EXPERIMENTAL]`):**
  - Optional custom fret button meshes (`YARG Rect`, `YARG Circ`, `YARG AF`) with press/hit/sustain animations, plus custom **Lane Colors**.

---

## Screenshots

![Stage Tour Keybind Manager (F9)](docs/keybind-manager.jpg)

![In-Game Menu with Updated Prompts](docs/in-game-menu.jpg)

---

## Building from Source

```powershell
dotnet build StageTourKeybindsPlugin\StageTourKeybinds.csproj -c Release -p:GameDir="D:\Jogos\STAGE.TOUR"
```

To package both release zips:

```powershell
powershell -ExecutionPolicy Bypass -File StageTourKeybindsPlugin\package.ps1 -GameDir "D:\Jogos\STAGE.TOUR"
```
