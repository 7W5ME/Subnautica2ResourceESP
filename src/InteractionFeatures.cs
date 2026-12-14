using System;
using System.Collections.Generic;

namespace SN2ESP {
// Runtime-only reach scaling for the local player.
// The pawn owns the gameplay abilities that gate world interaction and pickup:
//   GA_Interact_C.MaxDistance              float, centimetres (vanilla 200 = 2 m)
//   GA_Pickup_C.MaxDistance                float, centimetres (vanilla 200 = 2 m)
//   GA_Pickup_C.MaxPickupDistanceMeters    int,   metres    (vanilla 2)
//   WidgetInteractionComponent.InteractionDistance float, cm (vanilla 200)
// Both abilities are per-character instances (outer == pawn), so they are
// rediscovered after respawns. Values are captured before the first write and
// restored when the switch is turned off, the pawn changes, or the ESP exits.
internal sealed class InteractionFeatures:IDisposable {
    sealed class ReachTarget {
        internal ulong Object,Class;internal int Index;
        internal int IntOffset,FloatOffset;internal string Name;
    }
    readonly Reader r;
    readonly List<ReachTarget> targets=new List<ReachTarget>();
    readonly Dictionary<string,int> intOriginals=new Dictionary<string,int>();
    readonly Dictionary<string,float> floatOriginals=new Dictionary<string,float>();
    ulong hoverObject,hoverClass;int hoverIndex,forcedOffset,hoverMetersOffset,hoverMetersOriginal;bool hoverMetersCaptured;
    ulong lastPawn;long nextDiscover,nextUpdate;
    bool applied;
    internal string Status="长臂猿未启用";
    internal bool Applied{get{return applied;}}
    internal int Targets{get{return targets.Count;}}
    internal bool HoverReady{get{return ValidHover();}}
    internal InteractionFeatures(Reader reader){r=reader;}
    static long Now(){return DateTime.UtcNow.Ticks/TimeSpan.TicksPerMillisecond;}
    static float F(Reader reader,ulong address){return BitConverter.ToSingle(reader.Read(address,4),0);}
    static bool Valid(Reader reader,ReachTarget t){
        return t.Object>65536&&reader.Valid(t.Object,t.Index)&&reader.Q(t.Object+16)==t.Class&&(reader.U(t.Object+8)&0x30)==0;
    }
    bool ValidHover(){
        return hoverObject>65536&&r.Valid(hoverObject,hoverIndex)&&r.Q(hoverObject+16)==hoverClass&&(r.U(hoverObject+8)&0x30)==0;
    }
    static string IntKey(ulong address){return "I"+address.ToString("X");}
    static string FloatKey(ulong address){return "F"+address.ToString("X");}
    static int Off(Dictionary<string,int> props,string name,int fallback){int v;return props.TryGetValue(name,out v)?v:fallback;}
    void Add(ulong o,ulong cp,int intOffset,int floatOffset,string name){
        foreach(ReachTarget existing in targets)if(existing.Object==o&&existing.IntOffset==intOffset&&existing.FloatOffset==floatOffset)return;
        targets.Add(new ReachTarget{Object=o,Class=cp,Index=r.I(o+12),IntOffset=intOffset,FloatOffset=floatOffset,Name=name});
    }
    void Discover(ulong pawn){
        targets.Clear();hoverObject=0;hoverClass=0;hoverMetersCaptured=false;
        foreach(ulong o in r.AllObjects()){
            if((r.U(o+8)&0x30)!=0||r.Q(o+32)!=pawn)continue;
            ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
            string name=r.Name(o);
            if(name.StartsWith("Default__",StringComparison.Ordinal))continue;
            if(cn=="GA_Pickup_C"){
                Dictionary<string,int> props=r.Props(cp);
                Add(o,cp,Off(props,"MaxPickupDistanceMeters",0x540),Off(props,"MaxDistance",0x3D0),name);
            }else if(cn=="GA_Interact_C"){
                Dictionary<string,int> props=r.Props(cp);
                Add(o,cp,0,Off(props,"MaxDistance",0x3D0),name);
            }else if(cn=="WidgetInteractionComponent"){
                Dictionary<string,int> props=r.Props(cp);
                Add(o,cp,0,Off(props,"InteractionDistance",0x28C),name);
            }
        }
        foreach(ulong o in r.AllObjects()){
            if((r.U(o+8)&0x30)!=0)continue;
            ulong cp=r.Q(o+16);
            if(r.ClassName(cp)!="UWEInteractComponent")continue;
            ulong outer=r.Q(o+32);if(outer<65536)continue;
            string outerClass=r.ClassName(r.Q(outer+16));
            if(outerClass.IndexOf("PlayerController",StringComparison.Ordinal)<0)continue;
            int pawnOffset;
            if(!r.Props(r.Q(outer+16)).TryGetValue("Pawn",out pawnOffset))continue;
            if(r.Q(outer+(ulong)pawnOffset)!=pawn)continue;
            hoverObject=o;hoverClass=cp;hoverIndex=r.I(o+12);
            Dictionary<string,int> props=r.Props(cp);
            forcedOffset=Off(props,"ForcedHoverTargetActor",0xD8);
            hoverMetersOffset=Off(props,"UWEMaxHoverTargetMeters",0xC8);
            break;
        }
        Files.Log("long arm discovery: targets="+targets.Count+
            (targets.Count>0?" first="+targets[0].Name+" int=0x"+targets[0].IntOffset.ToString("X")+" float=0x"+targets[0].FloatOffset.ToString("X"):"")+
            " hover=0x"+hoverObject.ToString("X")+" forcedOff=0x"+forcedOffset.ToString("X"));
    }
    void Apply(Settings s){
        int meters=Math.Max(2,Math.Min(2000,s.LongArmMeters));
        float centimeters=meters*100f;
        int armed=0;
        foreach(ReachTarget t in targets.ToArray()){
            if(!Valid(r,t)){targets.Remove(t);continue;}
            bool ok=true;
            if(t.IntOffset>0){
                ulong address=t.Object+(ulong)t.IntOffset;
                string key=IntKey(address);int original;
                if(!intOriginals.TryGetValue(key,out original))intOriginals[key]=original=r.I(address);
                if(r.I(address)!=meters){if(!r.WInt(address,meters))ok=false;}
                if(r.I(address)!=meters)ok=false;
            }
            if(t.FloatOffset>0){
                ulong address=t.Object+(ulong)t.FloatOffset;
                string key=FloatKey(address);float original;
                if(!floatOriginals.TryGetValue(key,out original))floatOriginals[key]=original=F(r,address);
                if(Math.Abs(F(r,address)-centimeters)>0.5f){if(!r.WFloat(address,centimeters))ok=false;}
                if(Math.Abs(F(r,address)-centimeters)>0.5f)ok=false;
            }
            if(ok)armed++;
        }
        if(ValidHover()&&hoverMetersOffset>0){
            ulong address=hoverObject+(ulong)hoverMetersOffset;
            if(!hoverMetersCaptured){hoverMetersOriginal=r.I(address);hoverMetersCaptured=true;}
            if(r.I(address)!=meters)r.WInt(address,meters);
            if(r.I(address)==meters)armed++;
        }
        applied=armed>0;
    }
    void RestoreAll(){
        if(hoverMetersCaptured&&ValidHover()){
            ulong address=hoverObject+(ulong)hoverMetersOffset;
            if(r.I(address)!=hoverMetersOriginal)r.WInt(address,hoverMetersOriginal);
        }
        foreach(KeyValuePair<string,int> pair in intOriginals){
            ulong address=ulong.Parse(pair.Key.Substring(1),System.Globalization.NumberStyles.HexNumber);
            if(r.I(address)!=pair.Value)r.WInt(address,pair.Value);
        }
        foreach(KeyValuePair<string,float> pair in floatOriginals){
            ulong address=ulong.Parse(pair.Key.Substring(1),System.Globalization.NumberStyles.HexNumber);
            if(Math.Abs(F(r,address)-pair.Value)>0.001f)r.WFloat(address,pair.Value);
        }
        applied=false;
    }
    internal bool ForceHover(ulong actor){
        return ValidHover()&&forcedOffset>0&&r.WBytes(hoverObject+(ulong)forcedOffset,BitConverter.GetBytes(actor));
    }
    internal void ClearHover(){
        if(ValidHover()&&forcedOffset>0)r.WBytes(hoverObject+(ulong)forcedOffset,new byte[8]);
    }
    internal void Update(Settings s,ulong pawn,long now){
        if(now<nextUpdate)return;nextUpdate=now+200;
        if(!s.LongArmEnabled){
            if(applied||intOriginals.Count>0||floatOriginals.Count>0){RestoreAll();Status="长臂猿已关闭 · 原交互距离已恢复";}
            else Status="长臂猿已关闭";
            return;
        }
        if(pawn<65536){Status="等待本机角色";return;}
        if(pawn!=lastPawn||(targets.Count==0&&now>=nextDiscover)){
            if(pawn!=lastPawn)RestoreAll();
            Discover(pawn);lastPawn=pawn;
            nextDiscover=now+(targets.Count>0?15000:1000);
        }
        try{
            Apply(s);
            int meters=Math.Max(2,Math.Min(2000,s.LongArmMeters));
            Status=applied
                ?"长臂猿 "+meters+" 米 · 交互与拾取已写入 · "+targets.Count+" 个距离参数"
                :"长臂猿已启用 · 等待交互能力对象";
        }catch(Exception e){if(Status!=e.Message)Files.Log("long arm: "+e.Message);Status=e.Message;}
    }
    internal object Verify(Settings saved,ulong pawn){
        Settings off=saved.Clone();off.LongArmEnabled=false;
        nextUpdate=0;Update(off,pawn,Now());
        bool wasApplied=applied;
        Settings on=off.Clone();on.LongArmEnabled=true;on.LongArmMeters=120;
        nextUpdate=0;Update(on,pawn,Now()+5000);
        bool expectInt=false,expectFloat=false,intRead=true,floatRead=true;
        int intValue=0;float floatValue=0;
        foreach(ReachTarget t in targets.ToArray()){
            if(!Valid(r,t))continue;
            if(t.IntOffset>0){
                expectInt=true;intValue=r.I(t.Object+(ulong)t.IntOffset);
                if(intValue!=120)intRead=false;
            }
            if(t.FloatOffset>0){
                expectFloat=true;floatValue=F(r,t.Object+(ulong)t.FloatOffset);
                if(Math.Abs(floatValue-12000f)>1f)floatRead=false;
            }
        }
        nextUpdate=0;Update(off,pawn,Now()+10000);
        bool restored=true,intsRestored=true,floatsRestored=true;
        foreach(ReachTarget t in targets.ToArray()){
            if(!Valid(r,t))continue;
            if(t.IntOffset>0){
                ulong address=t.Object+(ulong)t.IntOffset;int original;
                if(intOriginals.TryGetValue(IntKey(address),out original)&&r.I(address)!=original){restored=false;intsRestored=false;}
            }
            if(t.FloatOffset>0){
                ulong address=t.Object+(ulong)t.FloatOffset;float original;
                if(floatOriginals.TryGetValue(FloatKey(address),out original)&&Math.Abs(F(r,address)-original)>0.5f){restored=false;floatsRestored=false;}
            }
        }
        nextUpdate=0;Update(saved,pawn,Now()+15000);nextUpdate=0;nextDiscover=0;
        bool passed=targets.Count>0&&intRead&&floatRead&&restored;
        return new{passed=passed,scope="live ability reach write, readback and restore; longer reach needs in-game observation",
            interact_readback=floatRead,pickup_int_readback=intRead,restored=restored,
            ints_restored=intsRestored,floats_restored=floatsRestored,
            expect_int=expectInt,expect_float=expectFloat,int_value=intValue,float_value=floatValue,
            targets=targets.Count,previous=new{applied=wasApplied}};
    }
    public void Dispose(){try{RestoreAll();}finally{targets.Clear();intOriginals.Clear();floatOriginals.Clear();}}
}
}
