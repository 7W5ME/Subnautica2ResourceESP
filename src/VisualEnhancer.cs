using System;
using System.Linq;
using System.Collections.Generic;

namespace SN2ESP {
// Reflected game-thread-consumed fields only: no code hooks and no guessed render-proxy offsets.
internal sealed class VisualEnhancer:IDisposable {
    sealed class Target {
        internal ulong Object,Class;internal int Index;internal uint Name,Number;
        internal string Kind;internal Dictionary<string,int> Props;
    }
    sealed class Patch {
        internal Target Owner;internal ulong Address,ArrayHeader,ArrayData,ArrayMaterial;
        internal byte[] Original,Last;internal byte Mask;internal string Group;
    }
    readonly Reader r;
    readonly List<Target> targets=new List<Target>();
    readonly Dictionary<ulong,Patch> patches=new Dictionary<ulong,Patch>();
    readonly Dictionary<ulong,Dictionary<string,int>> ppLayouts=new Dictionary<ulong,Dictionary<string,int>>();
    readonly Dictionary<Target,bool> validationCache=new Dictionary<Target,bool>();
    ulong ppStruct,underwaterStruct;long nextDiscover,nextUpdate;bool wasEnabled;
    internal string Status="视觉增强未启用";
    internal int Targets,Writes,Failures;
    internal VisualEnhancer(Reader reader){r=reader;}
    bool Valid(Target t){bool value;if(validationCache.TryGetValue(t,out value))return value;return validationCache[t]=r.Valid(t.Object,t.Index)&&r.Q(t.Object+16)==t.Class&&r.U(t.Object+24)==t.Name&&r.U(t.Object+28)==t.Number&&(r.U(t.Object+8)&0x30)==0;}
    bool Owned(ulong o,ulong pawn){
        HashSet<ulong> seen=new HashSet<ulong>();
        while(o>65536&&seen.Add(o)&&seen.Count<12){if(o==pawn)return true;o=r.Q(o+32);}return false;
    }
    void Discover(ulong pawn){
        targets.Clear();
        foreach(ulong o in r.AllObjects()){
            uint flags=r.U(o+8);if((flags&0x30)!=0)continue;
            ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
            if(cn=="ScriptStruct"&&r.Name(o)=="PostProcessSettings"){ppStruct=o;continue;}
            if(cn=="ScriptStruct"&&r.Name(o)=="UnderwaterPostProcessSettings"){underwaterStruct=o;continue;}
            string kind=null;
            if(cn=="GameEngine")kind="gamma";
            else if(cn=="PostProcessVolume"||cn=="PostProcessComponent"||cn=="UWEBiomePostProcessComponent")kind="post";
            else if(cn=="WaterBodyOceanComponent")kind="water";
            else if(cn.EndsWith("CameraComponent",StringComparison.Ordinal)&&Owned(o,pawn))kind="camera";
            if(kind==null)continue;
            targets.Add(new Target{Object=o,Class=cp,Index=r.I(o+12),Name=r.U(o+24),Number=r.U(o+28),Kind=kind,Props=r.Props(cp)});
        }
        Targets=targets.Count;
        Files.Log("visual discovery: targets="+Targets+" ppStruct=0x"+ppStruct.ToString("X"));
    }
    internal static byte MergeBits(byte current,byte source,byte mask){return (byte)((current&~mask)|(source&mask));}
    internal static bool Active(Settings s){return s.VisualBrighten||s.VisualExposure||s.VisualClearWater||s.VisualNoVignette||s.VisualNoMotionBlur||s.VisualLowBloom;}
    bool GroupEnabled(string group,Settings s){
        switch(group){case "gamma":return s.VisualBrighten;case "exposure":return s.VisualExposure;case "water":return s.VisualClearWater;
            case "vignette":return s.VisualNoVignette;case "blur":return s.VisualNoMotionBlur;case "bloom":return s.VisualLowBloom;default:return false;}
    }
    bool Guard(Patch p){return Valid(p.Owner)&&(p.ArrayHeader==0||(r.Q(p.ArrayHeader)==p.ArrayData&&r.I(p.ArrayHeader+8)>0&&r.I(p.ArrayHeader+8)<=64&&p.Address>=p.ArrayData&&p.Address+4<=p.ArrayData+(ulong)r.I(p.ArrayHeader+8)*16&&r.Q(p.Address+8)==p.ArrayMaterial));}
    void Put(Target owner,ulong address,byte[] desired,string group,byte mask,ulong arrayHeader,ulong arrayData){
        byte[] current;if(!r.TryRead(address,desired.Length,out current)){Failures++;return;}
        Patch p;
        if(!patches.TryGetValue(address,out p)){
            p=new Patch{Owner=owner,Address=address,Original=(byte[])current.Clone(),Mask=mask,Group=group,ArrayHeader=arrayHeader,ArrayData=arrayData,ArrayMaterial=arrayHeader==0?0:r.Q(address+8)};patches[address]=p;
        } else if(!Guard(p)) { patches.Remove(address);return; }
        // Packed override flags must have one independent patch per bit, not per byte.
        if(p.Mask!=mask){Failures++;return;}
        if(p.Last!=null){
            if(mask!=0){if((current[0]&mask)!=(p.Last[0]&mask))p.Original[0]=MergeBits(p.Original[0],current[0],mask);}
            else if(!current.SequenceEqual(p.Last))p.Original=(byte[])current.Clone();
        }
        byte[] write=(byte[])desired.Clone();if(mask!=0)write[0]=MergeBits(current[0],desired[0],mask);
        if(!current.SequenceEqual(write)){
            if(!r.WBytes(address,write)){Failures++;return;}Writes++;
        }
        p.Last=write;
    }
    void Float(Target t,ulong baseAddress,Dictionary<string,int> props,string name,float value,string group){
        int off;if(props.TryGetValue(name,out off))Put(t,baseAddress+(ulong)off,BitConverter.GetBytes(value),group,0,0,0);
    }
    // Refuse conflicting masks instead of overwriting another effect on a changed engine layout.
    void Effect(Target t,ulong address,Dictionary<string,int> props,string property,float value,string group){
        int off;BoolField flag;
        if(!props.TryGetValue(property,out off)||!r.TryBoolField(ppStruct,"bOverride_"+property,out flag)||flag.Mask==0)return;
        Float(t,address,props,property,value,group);
        Put(t,address+(ulong)flag.Offset,new[]{flag.Mask},group,flag.Mask,0,0);
    }
    void ClearBlendables(Target t,ulong address,Dictionary<string,int> props){
        int off;if(!props.TryGetValue("WeightedBlendables",out off))return;
        ulong header=address+(ulong)off,data=r.Q(header);int count=r.I(header+8),cap=r.I(header+12);
        if(data<65536||count<0||count>64||cap<count||cap>4096)return;
        for(int i=0;i<count;i++){
            ulong entry=data+(ulong)i*16,material=r.Q(entry+8);
            if(material<65536)continue;
            string name=r.Name(material);
            // Keep unrelated damage/story/scan post-process materials intact.
            bool water=t.Kind=="water"||r.ClassName(t.Class)=="UWEBiomePostProcessComponent"||
                name.IndexOf("Underwater",StringComparison.OrdinalIgnoreCase)>=0||name.IndexOf("WaterBlur",StringComparison.OrdinalIgnoreCase)>=0;
            if(water)Put(t,entry,BitConverter.GetBytes(0f),"water",0,header,data);
        }
    }
    void PostProcess(Target t,ulong address,Settings s){
        if(ppStruct<65536)return;
        Dictionary<string,int> props;if(!ppLayouts.TryGetValue(ppStruct,out props))ppLayouts[ppStruct]=props=r.Props(ppStruct);
        if(s.VisualExposure)Effect(t,address,props,"AutoExposureBias",s.VisualExposureBias/100f,"exposure");
        if(s.VisualNoVignette)Effect(t,address,props,"VignetteIntensity",0,"vignette");
        if(s.VisualNoMotionBlur)Effect(t,address,props,"MotionBlurAmount",0,"blur");
        if(s.VisualLowBloom)Effect(t,address,props,"BloomIntensity",0.1f,"bloom");
        if(s.VisualClearWater)ClearBlendables(t,address,props);
    }
    bool Restore(Patch p){
        if(p.Last==null||!Guard(p))return true;
        byte[] current;if(!r.TryRead(p.Address,p.Last.Length,out current)){Failures++;return false;}
        if(p.Mask!=0){
            if((current[0]&p.Mask)!=(p.Last[0]&p.Mask))return true;
            current[0]=MergeBits(current[0],p.Original[0],p.Mask);
        } else {if(!current.SequenceEqual(p.Last))return true;current=p.Original;}
        if(!r.WBytes(p.Address,current)){Failures++;return false;}return true;
    }
    internal void Update(Settings s,ulong pawn,long now){
        if(now<nextUpdate)return;nextUpdate=now+100;Writes=0;Failures=0;validationCache.Clear();
        bool enabled=Active(s);
        if(enabled&&(!wasEnabled||now>=nextDiscover)){Discover(pawn);nextDiscover=now+10000;}
        foreach(Patch p in patches.Values.ToArray()){
            if(!Guard(p)||(!GroupEnabled(p.Group,s)&&Restore(p)))patches.Remove(p.Address);
        }
        wasEnabled=enabled;
        if(!enabled){Status=patches.Count==0?"视觉增强已关闭 · 原画面已恢复":"视觉增强恢复中";return;}
        foreach(Target t in targets){
            if(!Valid(t))continue;
            if(t.Kind=="gamma"){
                if(s.VisualBrighten)Float(t,t.Object,t.Props,"DisplayGamma",s.VisualGamma/100f,"gamma");continue;
            }
            int off;
            string prop=t.Kind=="camera"?"PostProcessSettings":t.Kind=="water"?"CurrentPostProcessSettings":"Settings";
            if(t.Props.TryGetValue(prop,out off))PostProcess(t,t.Object+(ulong)off,s);
            int nested;
            if(t.Kind=="water"&&underwaterStruct>65536&&t.Props.TryGetValue("UnderwaterPostProcessSettings",out off)&&r.Props(underwaterStruct).TryGetValue("PostProcessSettings",out nested))PostProcess(t,t.Object+(ulong)off+(ulong)nested,s);
        }
        Status="视觉增强已应用 · "+Targets+" 个画面组件 · "+patches.Count+" 个参数"+(Failures>0?" · "+Failures+" 处写入失败":"");
    }
    public void Dispose(){validationCache.Clear();foreach(Patch p in patches.Values)if(!Restore(p))Files.Log("visual restore failed: 0x"+p.Address.ToString("X"));patches.Clear();targets.Clear();}
    internal object Verify(Settings saved,ulong pawn){
        List<object> results=new List<object>();bool passed=true;long now=DateTime.UtcNow.Ticks/TimeSpan.TicksPerMillisecond;
        Settings off=saved.Clone();off.VisualBrighten=off.VisualExposure=off.VisualClearWater=off.VisualNoVignette=off.VisualNoMotionBlur=off.VisualLowBloom=false;
        try {
            nextUpdate=0;Update(off,pawn,now);
            foreach(string group in new[]{"gamma","exposure","water","vignette","blur","bloom"}){
                Settings test=off.Clone();switch(group){case "gamma":test.VisualBrighten=true;break;case "exposure":test.VisualExposure=true;break;case "water":test.VisualClearWater=true;break;case "vignette":test.VisualNoVignette=true;break;case "blur":test.VisualNoMotionBlur=true;break;case "bloom":test.VisualLowBloom=true;break;}
                nextUpdate=0;Update(test,pawn,now+=5000);
                Patch[] written=patches.Values.Where(p=>p.Group==group&&p.Last!=null&&Guard(p)).ToArray();
                int matching=written.Count(p=>{byte[] b;return r.TryRead(p.Address,p.Last.Length,out b)&&(p.Mask==0?b.SequenceEqual(p.Last):(b[0]&p.Mask)==(p.Last[0]&p.Mask));});
                int errors=Failures;
                nextUpdate=0;Update(off,pawn,now+=5000);
                int restored=written.Count(p=>{byte[] b;return !Guard(p)||(r.TryRead(p.Address,p.Original.Length,out b)&&(p.Mask==0?b.SequenceEqual(p.Original):(b[0]&p.Mask)==(p.Original[0]&p.Mask)));});
                bool ok=written.Length>0&&matching==written.Length&&restored==written.Length&&errors==0&&Failures==0;
                passed&=ok;results.Add(new{group=group,passed=ok,parameters=written.Length,readback=matching,restored=restored,write_errors=errors});
            }
            Settings all=off.Clone();all.VisualBrighten=all.VisualExposure=all.VisualClearWater=all.VisualNoVignette=all.VisualNoMotionBlur=all.VisualLowBloom=true;
            nextUpdate=0;Update(all,pawn,now+=5000);
            Patch[] combined=patches.Values.Where(p=>p.Last!=null&&Guard(p)).ToArray();
            int combinedRead=combined.Count(p=>{byte[] b;return r.TryRead(p.Address,p.Last.Length,out b)&&(p.Mask==0?b.SequenceEqual(p.Last):(b[0]&p.Mask)==(p.Last[0]&p.Mask));});
            int combinedErrors=Failures;
            nextUpdate=0;Update(off,pawn,now+=5000);
            int combinedRestored=combined.Count(p=>{byte[] b;return !Guard(p)||(r.TryRead(p.Address,p.Original.Length,out b)&&(p.Mask==0?b.SequenceEqual(p.Original):(b[0]&p.Mask)==(p.Original[0]&p.Mask)));});
            bool combinedOk=combined.Length>0&&combinedRead==combined.Length&&combinedRestored==combined.Length&&combinedErrors==0&&Failures==0;
            passed&=combinedOk;results.Add(new{group="all_combined",passed=combinedOk,parameters=combined.Length,readback=combinedRead,restored=combinedRestored,write_errors=combinedErrors});
        } finally {nextUpdate=0;Update(saved,pawn,now+5000);nextUpdate=0;nextDiscover=0;}
        return new{passed=passed,scope="live parameter write/readback/restore; visual appearance requires in-game observation",targets=Targets,checks=results.ToArray()};
    }
}
}
