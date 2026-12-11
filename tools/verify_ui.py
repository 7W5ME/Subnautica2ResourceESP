"""Run live category/type/item control checks through the current UI instance."""
import json
from pathlib import Path
import time
from PIL import ImageGrab
root=Path(__file__).resolve().parents[1]
(root/'evidence').mkdir(exist_ok=True)
report=root/'evidence/filter-ui-verification.json'
before=report.stat().st_mtime_ns if report.exists() else 0
(root/'verify-filters.request').write_text('verify',encoding='ascii')
for _ in range(150):
    if report.exists() and report.stat().st_mtime_ns>before:
        result=json.loads(report.read_text(encoding='utf8'))
        print(json.dumps(result,ensure_ascii=False,indent=2))
        ImageGrab.grab().save(root/'evidence/menu-current.png')
        raise SystemExit(0 if result.get('passed') else 1)
    time.sleep(.1)
raise SystemExit('No fresh result. Start the current ESP and enter a game save.')
