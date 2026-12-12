"""Request a normal ESP exit and verify its pickup callsite was restored."""
import argparse
import json
from pathlib import Path
import time
from probe import Reader,k

def main():
    ap=argparse.ArgumentParser();ap.add_argument('pid',type=int);ap.add_argument('site',type=lambda x:int(x,0));ap.add_argument('expected',help='Five original bytes, e.g. E8-22-B8-FE-FF');args=ap.parse_args()
    root=Path(__file__).resolve().parents[1];expected=bytes.fromhex(args.expected.replace('-',' '));assert len(expected)==5
    r=Reader(args.pid)
    try:
        before=r.read(args.site,5)
        (root/'quit.request').write_text('detach verification',encoding='ascii')
        deadline=time.monotonic()+10
        after=before
        while time.monotonic()<deadline:
            after=r.read(args.site,5)
            if after==expected:break
            time.sleep(.1)
        report={'passed':before!=expected and after==expected,'site':hex(args.site),'before':before.hex('-'),'after':after.hex('-'),'expected':expected.hex('-')}
        (root/'evidence'/'economy-detach-test.json').write_text(json.dumps(report,indent=2),encoding='utf8')
        print(json.dumps(report));return 0 if report['passed'] else 1
    finally:k.CloseHandle(r.h)

if __name__=='__main__':raise SystemExit(main())
