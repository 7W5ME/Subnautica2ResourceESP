"""Read-only crafting / collection field inventory for a live supported game."""
import json
from pathlib import Path
import re
import struct
import sys
from probe import Reader, k
from probe_visual import module_base

def main():
    r=Reader(int(sys.argv[1]))
    try:
        base=module_base(int(sys.argv[1]))
        for pool,objects in [(0xc43ee00,0xc50d250),(0xc445e00,0xc514250)]:
            r.pool=base+pool;r.names.clear()
            if r.fname(0)=='None': go=base+objects;break
        else: raise RuntimeError('Unsupported layout')
        count=r.i(go+0x24);assert 1000<count<5000000
        chunks=r.q(go+0x10);classes={};examples={};structs={};functions=[]
        match=re.compile('craft|recipe|pickup|harvest|gather|resource(node|deposit|drop)|cheat|inventoryitem|itemquantity|itemcount|difficulty|session|gamestate|worldsettings|UWEItemData|UWEItemType|DropTable|GameConfig|GameSettings|ResourceSettings',re.I)
        for start in range(0,count,65536):
            data=r.read(r.q(chunks+(start//65536)*8),min(65536,count-start)*24)
            for j in range(len(data)//24):
                o=struct.unpack_from('<Q',data,j*24+8)[0]
                if o<65536:continue
                raw=r.read(o,40)
                if struct.unpack_from('<i',raw,12)[0]!=start+j:continue
                cp=struct.unpack_from('<Q',raw,16)[0];cn=r.name(cp)
                if cn=='Function':
                    name=r.name(o);owner=r.name(r.q(o+32))
                    if match.search(name) or owner in ('UWECraftingStatics','SN2CheatManager','UWEInventoryComponent','UWEResourceDropData'): functions.append({'name':name,'owner':owner,'object':hex(o),'native':hex(r.q(o+0xd8))})
                if cn=='ScriptStruct':
                    name=r.name(o)
                    if match.search(name): structs[name]=r.props(o)
                if not match.search(cn):continue
                if cp not in classes:classes[cp]={'class':cn,'props':r.props(cp)}
                flags=struct.unpack_from('<I',raw,8)[0]
                if flags&0x30:continue
                samples=examples.setdefault(cn,[])
                if len(samples)>=(512 if cn=='UWEItemType' else 4):continue
                values={}
                for name,off in classes[cp]['props'].items():
                    if re.search('count|quantity|amount|multiplier|input|output|require|ingredient|recipe|cost|free|consume',name,re.I) or (cn=='UWEItemType' and name in ('Category','TypeTag','bTool','bUnique','bNonSingleton','ActorClass','EquipmentSlot')):
                        b=r.read(o+off,24);ptr=struct.unpack_from('<Q',b)[0]
                        values[name]={'off':off,'raw':b.hex(),'int':struct.unpack_from('<i',b)[0],'ptr_name':r.name(ptr) if 65536<ptr<0x7fffffffffff else ''}
                        if name in ('Category','TypeTag','EquipmentSlot'):values[name]['tag']=r.fname(struct.unpack_from('<I',b)[0])
                samples.append({'ptr':hex(o),'name':r.name(o),'values':values})
        out={'pid':int(sys.argv[1]),'base':hex(base),'classes':list(classes.values()),'structs':structs,'examples':examples,'functions':functions}
        path=Path(__file__).resolve().parents[1]/'evidence'/'economy-probe.json'
        path.write_text(json.dumps(out,ensure_ascii=False,indent=2),encoding='utf8')
        print('EVIDENCE',path)
        for c in classes.values():
            if not c['class'].startswith('BP_'):print(c['class'],json.dumps({n:hex(o) for n,o in c['props'].items() if re.search('count|quantity|amount|multiplier|input|output|require|ingredient|recipe|cost|free|consume|pickup',n,re.I)}))
        print('STRUCTS',json.dumps(structs,ensure_ascii=False))
        print('FUNCTIONS',json.dumps(functions,ensure_ascii=False))
    finally:k.CloseHandle(r.h)

if __name__=='__main__':main()
