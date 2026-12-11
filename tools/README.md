# Developer tools

These scripts are optional reverse-engineering / regression helpers. They are **not** required to build or run the ESP.

## Requirements

- Python 3.9+
- `pip install pefile capstone pillow`
- UE4SS installed in the game for `probe.py` (it reads `ue4ss\UE4SS.log`)
- The ESP running as administrator for the verification scripts

## probe.py

Dumps the UE `FName` pool, `GUObjectArray`, candidate actors and reflected property offsets from the running game:

```powershell
python .\tools\probe.py --pid <Subnautica2-Win64-Shipping.exe PID> --game-dir "<SteamLibrary>\steamapps\common\Subnautica2\Subnautica2\Binaries\Win64"
```

`--game-dir` can be omitted when the process executable path contains the UE4SS log directory, or set `SN2_GAME_DIR`. Output is written to `evidence\probe.json`.

## verify_ui.py / verify_keyboard.py

Send a request file to the running ESP and wait for its fresh JSON report:

```powershell
python .\tools\verify_ui.py
python .\tools\verify_keyboard.py
```

`verify_keyboard.py` requires the game window to be foreground; it sends real key events and restores the display toggle. `verify_ui.py` also captures `evidence\menu-current.png` with Pillow.

The `evidence\` directory is intentionally ignored by Git.
