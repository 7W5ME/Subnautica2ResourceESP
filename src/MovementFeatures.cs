using System;
using System.Collections.Generic;

namespace SN2ESP {
// Runtime-only movement scaling for the local pawn.
// Speed writes UWEMovementAttributeSet.MaxWalkSpeed / MaxSwimSpeed (base and
// current) plus the movement component's replicated floats. Dash travel in this
// game is driven by the dash ability's acceleration (the duration multiplier
// does not change travel), so a target distance is mapped onto that value with
// the measured two-point calibration below and restored on disable.
internal sealed class MovementFeatures:IDisposable {
    sealed class SetRef {
        internal ulong Object,Class;internal int Index;
        internal Dictionary<string,int> Props;
    }
    sealed class DashRef {
        internal ulong Object,Class;internal int Index;
        internal int DurationOffset,AccelerationOffset,CooldownOffset;
        internal double Duration,OriginalDuration,Acceleration,OriginalAcceleration;internal string Name;
    }
    sealed class PointerEntry {
        internal ulong Address,Value;internal bool Applied;
    }
    sealed class Entry {
        internal ulong Address;internal bool Pair;internal float Base,Current;internal bool Applied;internal string Group;
    }
    sealed class DoubleEntry {
        internal ulong Address;internal double Value;internal bool Applied;
    }
    // Calibration measured in game: acceleration 5000 cm/s^2 -> ~8.65 m and
    // ~19,500 -> ~46.6 m over the full coast. Travel grows super-linearly with
    // acceleration because the exit speed extends the glide, so distance is
    // modelled as D = 8.65 * (a / 5000) ^ 1.24.
    const double BaseAcceleration=5000, BaseMeters=8.65, DistanceExponent=1.24;
    readonly Reader r;
    readonly List<SetRef> sets=new List<SetRef>();
    readonly List<DashRef> dashes=new List<DashRef>();
    readonly Dictionary<string,Entry> floats=new Dictionary<string,Entry>();
    readonly Dictionary<string,DoubleEntry> doubles=new Dictionary<string,DoubleEntry>();
    readonly Dictionary<string,PointerEntry> pointers=new Dictionary<string,PointerEntry>();
    readonly Dictionary<string,double> baselines=new Dictionary<string,double>();
    ulong movementComponent;int compWalk,compSwim,compCrouch;bool compResolved;
    long nextDiscover,nextUpdate;ulong lastPawn;
    bool speedApplied,dashApplied,noCooldownApplied;
    internal string Status="移动与冲刺未启用";
    internal bool SpeedApplied{get{return speedApplied;}}
    internal bool DashApplied{get{return dashApplied;}}
    internal bool NoCooldownApplied{get{return noCooldownApplied;}}
    internal int Targets{get{return sets.Count+dashes.Count;}}
    internal MovementFeatures(Reader reader){r=reader;}
    static long Now(){return DateTime.UtcNow.Ticks/TimeSpan.TicksPerMillisecond;}
    static float F(Reader reader,ulong address){return BitConverter.ToSingle(reader.Read(address,4),0);}
    static double D(Reader reader,ulong address){return BitConverter.ToDouble(reader.Read(address,8),0);}
    static bool ValidSet(Reader reader,SetRef s){return s.Object>65536&&reader.Valid(s.Object,s.Index)&&reader.Q(s.Object+16)==s.Class&&(reader.U(s.Object+8)&0x30)==0;}
    static bool ValidDash(Reader reader,DashRef d){return d.Object>65536&&reader.Valid(d.Object,d.Index)&&reader.Q(d.Object+16)==d.Class&&(reader.U(d.Object+8)&0x30)==0;}
    // Homogeneous model used by unit tests and the status line.
    internal static double TargetDuration(double meters,double acceleration){
        if(meters<=0||acceleration<=0)return 0;
        return Math.Sqrt(2*meters*100/acceleration);
    }
    internal static double BaselineMeters(double duration,double acceleration){
        return acceleration<=0||duration<=0?0:0.5*acceleration*duration*duration/100;
    }
    internal static double AccelerationFor(double meters,double original){
        double baseline=original<=0?BaseMeters:BaseMeters*(original/BaseAcceleration);
        if(meters<=0||baseline<=0)return original;
        double value=original*Math.Pow(meters/baseline,1/DistanceExponent);
        return Math.Max(original*0.2,Math.Min(original*40,value));
    }
    static int Off(Dictionary<string,int> props,string name,int fallback){int v;return props.TryGetValue(name,out v)?v:fallback;}
    void Discover(ulong pawn){
        sets.Clear();dashes.Clear();movementComponent=0;compResolved=false;
        foreach(ulong o in r.AllObjects()){
            if((r.U(o+8)&0x30)!=0||r.Q(o+32)!=pawn)continue;
            ulong cp=r.Q(o+16);string cn=r.ClassName(cp);
            string name=r.Name(o);
            if(name.StartsWith("Default__",StringComparison.Ordinal))continue;
            if(cn=="UWEMovementAttributeSet")sets.Add(new SetRef{Object=o,Class=cp,Index=r.I(o+12),Props=r.Props(cp)});
            else if(cn=="UWECharacterMovementComponent"&&movementComponent==0)movementComponent=o;
            else if(cn.IndexOf("Dash",StringComparison.OrdinalIgnoreCase)>=0&&cn.EndsWith("_C",StringComparison.Ordinal)){
                Dictionary<string,int> props=r.Props(cp);int dur,acc;
                if(!props.TryGetValue("Dash Duration",out dur)||!props.TryGetValue("Dash Acceleration",out acc))continue;
                double duration=D(r,o+(ulong)dur),acceleration=D(r,o+(ulong)acc);
                string durationKey=o.ToString("X")+"D",accelerationKey=o.ToString("X")+"A";
                double originalDuration,originalAcceleration;
                if(!baselines.TryGetValue(durationKey,out originalDuration))baselines[durationKey]=originalDuration=duration;
                if(!baselines.TryGetValue(accelerationKey,out originalAcceleration))baselines[accelerationKey]=originalAcceleration=acceleration;
                int cooldown;props.TryGetValue("CooldownGameplayEffectClass",out cooldown);
                dashes.Add(new DashRef{Object=o,Class=cp,Index=r.I(o+12),DurationOffset=dur,AccelerationOffset=acc,CooldownOffset=cooldown,
                    Duration=duration,OriginalDuration=originalDuration,Acceleration=acceleration,OriginalAcceleration=originalAcceleration,Name=cn});
            }
        }
        if(movementComponent>65536){
            Dictionary<string,int> mp=r.Props(r.Q(movementComponent+16));
            compWalk=Off(mp,"MaxWalkSpeed",0x288);compSwim=Off(mp,"MaxSwimSpeed",0x290);compCrouch=Off(mp,"MaxWalkSpeedCrouched",0x28C);
            compResolved=compWalk>0&&compSwim>0;
        }
        Files.Log("movement discovery: sets="+sets.Count+" dashes="+dashes.Count+" component=0x"+movementComponent.ToString("X")+
            (dashes.Count>0?" dash0=0x"+dashes[0].Object.ToString("X")+" dur="+dashes[0].OriginalDuration.ToString("0.###")+"s accel="+dashes[0].OriginalAcceleration.ToString("0.####"):""));
    }
    Entry FloatEntry(ulong address,bool pair,float baseValue,float current,string group){
        string key=address.ToString("X")+(pair?"P":"S");Entry e;
        if(!floats.TryGetValue(key,out e))floats[key]=e=new Entry{Address=address,Pair=pair,Base=baseValue,Current=current,Group=group};
        return e;
    }
    void WriteEntry(Entry e,float baseValue,float current){
        bool ok=e.Pair?r.WFloat(e.Address,baseValue)&&r.WFloat(e.Address+4,current):r.WFloat(e.Address,current);
        if(!ok)throw new InvalidOperationException("移动参数写入失败");
        e.Applied=true;
    }
    void ScaleAttribute(SetRef set,int offset,float scale){
        if(offset<0)return;
        Entry e=FloatEntry(set.Object+(ulong)offset+8,true,F(r,set.Object+(ulong)offset+8),F(r,set.Object+(ulong)offset+12),"speed");
        WriteEntry(e,e.Base*scale,e.Current*scale);
    }
    void ApplySpeed(Settings s){
        float scale=Math.Max(0.1f,Math.Min(10f,s.MoveSpeedPercent/100f));
        foreach(SetRef set in sets.ToArray()){
            if(!ValidSet(r,set)){sets.Remove(set);continue;}
            ScaleAttribute(set,Off(set.Props,"MaxWalkSpeed",0x48),scale);
            ScaleAttribute(set,Off(set.Props,"MaxSwimSpeed",0x58),scale);
        }
        if(movementComponent>65536&&compResolved){
            Entry walk=FloatEntry(movementComponent+(ulong)compWalk,false,0,F(r,movementComponent+(ulong)compWalk),"speed");
            WriteEntry(walk,0,walk.Current*scale);
            Entry swim=FloatEntry(movementComponent+(ulong)compSwim,false,0,F(r,movementComponent+(ulong)compSwim),"speed");
            WriteEntry(swim,0,swim.Current*scale);
            if(compCrouch>0){
                Entry crouch=FloatEntry(movementComponent+(ulong)compCrouch,false,0,F(r,movementComponent+(ulong)compCrouch),"speed");
                WriteEntry(crouch,0,crouch.Current*scale);
            }
        }
        speedApplied=true;
    }
    void ApplyDash(Settings s){
        if(dashes.Count==0){dashApplied=false;return;}
        int applied=0;
        foreach(DashRef dash in dashes.ToArray()){
            if(!ValidDash(r,dash)){dashes.Remove(dash);continue;}
            double target=AccelerationFor(s.DashDistanceMeters,dash.OriginalAcceleration);
            if(target<=0)continue;
            ulong address=dash.Object+(ulong)dash.AccelerationOffset;
            string key=address.ToString("X")+"A";DoubleEntry e;
            if(!doubles.TryGetValue(key,out e))doubles[key]=e=new DoubleEntry{Address=address,Value=D(r,address)};
            if(!r.WBytes(address,BitConverter.GetBytes(target)))throw new InvalidOperationException("冲刺加速度写入失败");
            e.Applied=true;applied++;
        }
        dashApplied=applied>0;
    }
    void RestoreFloats(string group){
        foreach(Entry e in floats.Values){
            if(!e.Applied)continue;
            if(group!=null&&e.Group!=group)continue;
            if(e.Pair){r.WFloat(e.Address,e.Base);r.WFloat(e.Address+4,e.Current);}
            else r.WFloat(e.Address,e.Current);
            e.Applied=false;
        }
    }
    void RestoreDoubles(){
        foreach(DoubleEntry e in doubles.Values){
            if(!e.Applied)continue;
            r.WBytes(e.Address,BitConverter.GetBytes(e.Value));e.Applied=false;
        }
    }
    void ApplyNoCooldown(){
        int applied=0;
        foreach(DashRef dash in dashes.ToArray()){
            if(!ValidDash(r,dash)||dash.CooldownOffset<=0)continue;
            ulong address=dash.Object+(ulong)dash.CooldownOffset;
            ulong current=r.Q(address);
            string key=address.ToString("X")+"C";PointerEntry e;
            if(current==0){if(pointers.TryGetValue(key,out e)&&e.Applied)applied++;continue;}
            if(!pointers.TryGetValue(key,out e))pointers[key]=e=new PointerEntry{Address=address,Value=current};
            if(!r.WBytes(address,BitConverter.GetBytes(0UL)))throw new InvalidOperationException("冲刺冷却写入失败");
            e.Applied=true;applied++;
        }
        noCooldownApplied=applied>0;
    }
    void RestorePointers(){
        foreach(PointerEntry e in pointers.Values){
            if(!e.Applied)continue;
            r.WBytes(e.Address,BitConverter.GetBytes(e.Value));e.Applied=false;
        }
    }
    internal void Update(Settings s,ulong pawn,long now){
        if(now<nextUpdate)return;nextUpdate=now+100;
        bool wantSpeed=s.CustomMoveSpeedEnabled&&s.MoveSpeedPercent!=100;
        bool wantDash=s.CustomDashDistanceEnabled;
        bool wantNoCooldown=s.CustomDashNoCooldown;
        if(!wantSpeed)RestoreFloats("speed");
        if(!wantDash)RestoreDoubles();
        if(!wantNoCooldown)RestorePointers();
        if(!wantSpeed&&!wantDash&&!wantNoCooldown){speedApplied=dashApplied=noCooldownApplied=false;Status="移动与冲刺已关闭 · 原参数已恢复";return;}
        if(pawn<65536){Status="等待本机角色";return;}
        if(pawn!=lastPawn||now>=nextDiscover||(sets.Count==0&&wantSpeed)||(dashes.Count==0&&wantDash)){Discover(pawn);lastPawn=pawn;nextDiscover=now+20000;}
        try{
            if(wantSpeed)ApplySpeed(s);else speedApplied=false;
            if(wantDash)ApplyDash(s);else dashApplied=false;
            if(wantNoCooldown)ApplyNoCooldown();else noCooldownApplied=false;
            List<string> parts=new List<string>();
            if(wantSpeed)parts.Add("移动 "+(s.MoveSpeedPercent/100.0).ToString("0.##")+" 倍");
            if(wantDash)parts.Add("冲刺 "+s.DashDistanceMeters+" 米（原版实测约 "+BaseMeters.ToString("0.#")+" 米）");
            if(wantNoCooldown)parts.Add("冲刺无冷却");
            Status=string.Join(" · ",parts.ToArray())+" · "+Targets+" 个参数对象"+(speedApplied&&wantSpeed?" · 速度已写入":"")+(dashApplied&&wantDash?" · 冲刺已写入":"")+(noCooldownApplied&&wantNoCooldown?" · 冷却已清":"");
        }catch(Exception e){if(Status!=e.Message)Files.Log("movement: "+e.Message);Status=e.Message;}
    }
    internal object Verify(Settings saved,ulong pawn){
        Settings off=saved.Clone();off.CustomMoveSpeedEnabled=false;off.CustomDashDistanceEnabled=false;off.CustomDashNoCooldown=false;
        nextUpdate=0;Update(off,pawn,Now());
        bool wasSpeed=speedApplied,wasDash=dashApplied;
        Settings on=off.Clone();on.CustomMoveSpeedEnabled=true;on.MoveSpeedPercent=200;
        nextUpdate=0;Update(on,pawn,Now()+5000);
        float walk=0;bool speedRead=false;
        foreach(SetRef set in sets.ToArray()){
            if(!ValidSet(r,set))continue;
            int offset=Off(set.Props,"MaxWalkSpeed",0x48);
            walk=F(r,set.Object+(ulong)offset+12);
            Entry e;if(floats.TryGetValue((set.Object+(ulong)offset+8).ToString("X")+"P",out e)&&Math.Abs(walk-e.Base*2)<0.5f)speedRead=true;
        }
        Settings dashOn=off.Clone();dashOn.CustomDashDistanceEnabled=true;dashOn.DashDistanceMeters=10;
        nextUpdate=0;Update(dashOn,pawn,Now()+6000);
        double acceleration=0;bool dashRead=false;
        foreach(DashRef dash in dashes.ToArray()){
            if(!ValidDash(r,dash))continue;
            acceleration=D(r,dash.Object+(ulong)dash.AccelerationOffset);
            double expected=AccelerationFor(10,dash.OriginalAcceleration);
            if(expected>0&&Math.Abs(acceleration-expected)<0.01)dashRead=true;
        }
        Settings noCd=off.Clone();noCd.CustomDashNoCooldown=true;
        nextUpdate=0;Update(noCd,pawn,Now()+7000);
        bool cooldownCleared=false;
        foreach(DashRef dash in dashes.ToArray()){
            if(!ValidDash(r,dash)||dash.CooldownOffset<=0)continue;
            if(r.Q(dash.Object+(ulong)dash.CooldownOffset)==0)cooldownCleared=true;
        }
        nextUpdate=0;Update(off,pawn,Now()+10000);
        bool restored=true,restoredFloats=true,restoredDoubles=true,restoredPointers=true;
        foreach(Entry e in floats.Values){
            if(e.Pair){if(Math.Abs(F(r,e.Address)-e.Base)>0.5f||Math.Abs(F(r,e.Address+4)-e.Current)>0.5f){restored=false;restoredFloats=false;}}
            else if(Math.Abs(F(r,e.Address)-e.Current)>0.5f){restored=false;restoredFloats=false;}
        }
        foreach(DoubleEntry e in doubles.Values)if(Math.Abs(D(r,e.Address)-e.Value)>0.0005){restored=false;restoredDoubles=false;}
        foreach(PointerEntry e in pointers.Values)if(r.Q(e.Address)!=e.Value){restored=false;restoredPointers=false;}
        nextUpdate=0;Update(saved,pawn,Now()+15000);nextUpdate=0;nextDiscover=0;
        return new{passed=speedRead&&dashRead&&cooldownCleared&&restored,scope="live attribute/ability write, readback and restore; real walking speed and dash travel need in-game observation",
            speed_readback=speedRead,dash_acceleration_readback=dashRead,no_cooldown_cleared=cooldownCleared,restored=restored,
            restored_floats=restoredFloats,restored_doubles=restoredDoubles,restored_pointers=restoredPointers,walk_speed=walk,dash_acceleration=acceleration,
            sets=sets.Count,dashes=dashes.Count,previous=new{speed_applied=wasSpeed,dash_applied=wasDash}};
    }
    public void Dispose(){try{RestoreFloats(null);RestoreDoubles();RestorePointers();}finally{sets.Clear();dashes.Clear();}}
}
}
