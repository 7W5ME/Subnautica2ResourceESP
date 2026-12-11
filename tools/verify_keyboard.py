"""Request real keyboard integration checks from the running ESP instance."""
import json
import pathlib
import time
root = pathlib.Path(__file__).resolve().parents[1]
report = root / 'evidence/keyboard-verification.json'
before = report.stat().st_mtime_ns if report.exists() else 0
(root / 'verify-keyboard.request').write_text('verify', encoding='ascii')
print('Switch to the game. ESP will test menu keys and restore the display setting.', flush=True)
for _ in range(850):
    if report.exists() and report.stat().st_mtime_ns > before:
        try:
            result = json.loads(report.read_text(encoding='utf8'))
        except (ValueError, OSError):
            time.sleep(.1)
            continue
        print(json.dumps(result, ensure_ascii=False, indent=2))
        raise SystemExit(0 if result.get('passed') else 1)
    time.sleep(.1)
raise SystemExit('No fresh result: check game focus, running instance and ResourceESP.log.')
