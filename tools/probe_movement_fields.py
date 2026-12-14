"""Read-only movement and dash property discovery for the running game."""
import json, struct, sys, re
from pathlib import Path
from probe import Reader, k
from probe_visual import module_base

def main():
    pid=int(sys.argv[1]);r=Reader(pid)
    try:
        base=module_base(pid)
        for pool,table in ((0xC43EE00,0xC50D250),(0xC445E00,0xC514250)):
            r.pool=base+pool;r.names.clear()
            if r.fname(0)=='None':go=base+table;break
        else:raise RuntimeError('Unsupported layout')
        count=r.i(go+0x24);chunks=r.q(go+0x10);objs=[];classes={}
        for start in range(0,count,65536):
            raw=r.read(r.q(chunks+8*(start//65536)),min(65536,count-start)*24)
            for j in range(len(raw)//24):
                o=struct.unpack_from('<Q',raw,j*24+8)[0]
                if o<65536:continue
                h=r.read(o,40)
                if struct.unpack_from('<i',h,12)[0]!=start+j:continue
                cp=struct.unpack_from('<Q',h,16)[0]
                if cp not in classes:classes[cp]=r.name(cp)
                objs.append((o,cp,struct.unpack_from('<I',h,8)[0]))
        def val(o,off):
            b=r.read(o+off,16);q=struct.unpack_from('<Q',b)[0]
            return {'off':off,'hex':hex(off),'raw':b.hex(),'float':struct.unpack_from('<f',b)[0],'double':struct.unpack_from('<d',b)[0],'int':struct.unpack_from('<i',b)[0],'ptr':hex(q),'ptr_name':r.name(q) if 65536<q<0x7fffffffffff else ''}
        selected=[];defs={};functions=[]
        match=re.compile('dash|sprint|movement|locomotion|swim|speed|characterattribute',re.I)
        for o,cp,flags in objs:
            cn=classes[cp];nm=r.name(o)
            if cn=='Function' and match.search(nm):functions.append({'name':nm,'owner':r.name(r.q(o+32)),'native':hex(r.q(o+0xd8))})
            if not (match.search(cn) or (cn in ('Class','BlueprintGeneratedClass','ScriptStruct') and match.search(nm))):continue
            if cn in ('Class','BlueprintGeneratedClass','ScriptStruct'):
                props=r.props(o);defs[nm]={'object':hex(o),'class':cn,'props':props};continue
            if flags&0x30:continue
            props=r.props(cp)
            picked={name:val(o,off) for name,off in props.items() if match.search(name) or match.search(cn) and (len(props)<45 or re.search('accel|friction|velocity|duration|distance|multiplier|rate|power|strength|time',name,re.I))}
            if picked:selected.append({'ptr':hex(o),'name':nm,'class':cn,'outer':hex(r.q(o+32)),'outer_name':r.name(r.q(o+32)),'props':picked})
        out={'pid':pid,'base':hex(base),'count':count,'definitions':defs,'instances':selected,'functions':functions}
        dest=Path(__file__).resolve().parents[1]/'evidence'/'movement-fields-probe.json';dest.write_text(json.dumps(out,ensure_ascii=False,indent=2,allow_nan=True),encoding='utf8')
        print('EVIDENCE',dest)
        print('DEFINITIONS',json.dumps({n:d for n,d in defs.items() if re.search('dash|sprint|player.*movement|movement.*attribute',n,re.I)},ensure_ascii=False))
        print('INSTANCES',json.dumps([s for s in selected if not s['name'].startswith('Default__') and re.search('dash|sprint|player.*movement|movement.*attribute',s['class'],re.I)],ensure_ascii=False))
    finally:k.CloseHandle(r.h)

if __name__=='__main__':main()
