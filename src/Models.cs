using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Web.Script.Serialization;

namespace SN2ESP {
public class Rule {
    public bool Enabled=true;
    public string Keyword="";
    public string Label="";
    public string Shape="跟随全局";
    public string Color="#70E1F2";
    public int Distance=0;
    public string Icon="";
    public Rule() {}
    public Rule(string word,string label,string color) { Keyword=word;Label=label;Color=color; }
}
internal static class AutoPickupCatalog {
    internal static readonly string[] Classes={
        "BP_SpineyTail_C","BP_Pneumo_C","BP_JellyRing_C","BP_WaterSlug_C","BP_Sandspear_Juvenile_C",
        "BP_Halfmoon_C","BP_Quadrate_C","BP_SeaOlive_C","BP_Geordie_C","BP_ElectricGeordie_C",
        "BP_FlashSlug_C","BP_ScoutRay_C","BP_Houndgar_C","BP_Marrowbreach_C","BP_NibblerShark_C",
        "BP_Seafrog_C","BP_FlashFish_C"
    };
    internal static readonly string[] Labels={
        "脊尾鱼","Pneumo","水母环","水蛞蝓","沙矛幼体","半月鱼","方鱼","海橄榄","Geordie","电Geordie",
        "闪光蛞蝓","侦察鳐","猎犬鱼","髓裂鱼","啃咬鲨","海蛙","闪光鱼"
    };
    internal static List<string> DefaultList(){return new List<string>(Classes);}
    internal static string Label(string cls){
        for(int i=0;i<Classes.Length;i++)if(Classes[i]==cls)return Labels[i];
        return cls;
    }
}
public class Settings {
    public int Version=3;
    public bool Enabled=true,Labels=true,Distances=true,AvoidOverlap=true,ShowStatus=true;
    public string Shape="菱形";
    public int MaxDistance=180,MarkerSize=12,FontSize=11,Opacity=95,MaxMarkers=90,RefreshMs=33;
    public bool Metals=true,Minerals=true,Plants=false,Tech=true,Organic=false,Other=false;
    public bool Ores=true;
    public int BackpackCapacity=0;
    public bool BackpackAutoApply=false;
    public bool GodMode=false,NoFoodDrain=false,NoWaterDrain=false,NoOxygenDrain=false,NoSuffocation=false,InfiniteBattery=false;
    public bool VisualBrighten=false,VisualExposure=false,VisualClearWater=false,VisualNoVignette=false,VisualNoMotionBlur=false,VisualLowBloom=false;
    public int VisualGamma=300,VisualExposureBias=150;
    public bool NoCraftMaterials=false,PickupMultiplierEnabled=false;
    public int PickupMultiplier=1;
    public bool CustomMoveSpeedEnabled=false,CustomDashDistanceEnabled=false,CustomDashNoCooldown=false;
    public int MoveSpeedPercent=100,DashDistanceMeters=10;
    public bool LongArmEnabled=false;
    public int LongArmMeters=50;
    public bool AutoPickupEnabled=false;
    public int AutoPickupMeters=30;
    public string AutoPickupKey="E";
    public List<string> AutoPickupClasses=AutoPickupCatalog.DefaultList();
    public List<string> HiddenForms=new List<string>();
    public List<string> KnownResourceClasses=new List<string>();
    public List<string> HiddenClasses=new List<string>();
    public List<Rule> Rules=new List<Rule>();
    public void Clamp() {
        MaxDistance=Math.Max(5,Math.Min(2000,MaxDistance)); MarkerSize=Math.Max(3,Math.Min(64,MarkerSize));
        FontSize=Math.Max(8,Math.Min(24,FontSize)); Opacity=Math.Max(20,Math.Min(100,Opacity));
        MaxMarkers=Math.Max(1,Math.Min(500,MaxMarkers)); RefreshMs=Math.Max(16,Math.Min(100,RefreshMs));
        BackpackCapacity=Math.Max(0,Math.Min(500,BackpackCapacity));
        VisualGamma=Math.Max(220,Math.Min(440,VisualGamma));VisualExposureBias=Math.Max(0,Math.Min(300,VisualExposureBias));
        PickupMultiplier=Math.Max(1,Math.Min(100,PickupMultiplier));
        MoveSpeedPercent=Math.Max(10,Math.Min(1000,MoveSpeedPercent));DashDistanceMeters=Math.Max(1,Math.Min(100,DashDistanceMeters));
        LongArmMeters=Math.Max(2,Math.Min(2000,LongArmMeters));
        AutoPickupMeters=Math.Max(3,Math.Min(300,AutoPickupMeters));
        if(AutoPickupKey!="E"&&AutoPickupKey!="F"&&AutoPickupKey!="左键"&&AutoPickupKey!="右键")AutoPickupKey="E";
        if(AutoPickupClasses==null)AutoPickupClasses=AutoPickupCatalog.DefaultList();
        AutoPickupClasses=AutoPickupClasses.Where(c=>!string.IsNullOrEmpty(c)).Distinct().ToList();
        if(Shape!="点" && Shape!="菱形" && Shape!="图标") Shape="菱形";
        if(Rules==null) Rules=new List<Rule>(); if(HiddenClasses==null) HiddenClasses=new List<string>();
        if(HiddenForms==null)HiddenForms=new List<string>();if(KnownResourceClasses==null)KnownResourceClasses=new List<string>();
        if(Version<3){
            Ores=Metals||Minerals||Rules.Any(r=>r!=null&&r.Enabled&&new[]{"metal","mineral"}.Contains(Catalog.Category(r.Keyword??"")));
            Plants=Plants||Rules.Any(r=>r!=null&&r.Enabled&&Catalog.Category(r.Keyword??"")=="plant");
            Tech=Tech||Rules.Any(r=>r!=null&&r.Enabled&&Catalog.Category(r.Keyword??"")=="tech");
            Organic=Organic||Rules.Any(r=>r!=null&&r.Enabled&&Catalog.Category(r.Keyword??"")=="organic");Version=3;
        }
        Metals=Minerals=Ores;
        Rules=Rules.Where(r=>r!=null).Take(200).ToList();
        foreach(Rule r in Rules) { r.Keyword=(r.Keyword??"").Trim(); r.Label=(r.Label??"").Trim(); r.Shape=r.Shape??"跟随全局"; r.Icon=r.Icon??""; r.Distance=Math.Max(0,Math.Min(2000,r.Distance)); }
    }
    public bool CategoryEnabled(string cat) { switch(cat) { case "ore":case "metal":case "mineral":return Ores;case "plant":return Plants;case "tech":return Tech;case "organic":return Organic;default:return Other; } }
    public void SetCategory(string cat,bool value){switch(cat){case "ore":Ores=Metals=Minerals=value;break;case "plant":Plants=value;break;case "tech":Tech=value;break;case "organic":Organic=value;break;default:Other=value;break;}}
    public Settings Clone() { return Files.Json.Deserialize<Settings>(Files.Json.Serialize(this)); }
}
internal static class Files {
    internal static readonly string Dir=AppDomain.CurrentDomain.BaseDirectory;
    internal static readonly JavaScriptSerializer Json=new JavaScriptSerializer { MaxJsonLength=16000000 };
    internal static string PathOf(string file) { return Path.Combine(Dir,file); }
    internal static void WriteJson(string file,object value) {
        string path=PathOf(file),temp=path+".new";
        string dir=Path.GetDirectoryName(path);if(!string.IsNullOrEmpty(dir))Directory.CreateDirectory(dir);
        File.WriteAllText(temp,Json.Serialize(value),new System.Text.UTF8Encoding(false));
        if(File.Exists(path)) File.Replace(temp,path,path+".bak"); else File.Move(temp,path);
    }
    internal static Settings Load() {
        foreach(string f in new[]{"settings.json","settings.json.bak"}) try { if(File.Exists(PathOf(f))) { Settings s=Json.Deserialize<Settings>(File.ReadAllText(PathOf(f)));s.Clamp();return s; } } catch(Exception e) { Log("settings: "+e.Message); }
        return new Settings();
    }
    internal static void Log(string message) { try { File.AppendAllText(PathOf("ResourceESP.log"),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+" "+message+Environment.NewLine); } catch {} }
    internal static Color ParseColor(string value,Color fallback) { try { return ColorTranslator.FromHtml(value); } catch { return fallback; } }
}
internal struct V3 {
    public double X,Y,Z;
    public V3(double x,double y,double z) { X=x;Y=y;Z=z; }
    public static V3 operator -(V3 a,V3 b) { return new V3(a.X-b.X,a.Y-b.Y,a.Z-b.Z); }
    public static V3 Zero { get { return new V3(0,0,0); } }
    public double Dot(V3 v) { return X*v.X+Y*v.Y+Z*v.Z; }
    public double Length { get { return Math.Sqrt(X*X+Y*Y+Z*Z); } }
    public bool Valid { get { return !double.IsNaN(X+Y+Z) && !double.IsInfinity(X+Y+Z) && Math.Abs(X)<1e10 && Math.Abs(Y)<1e10 && Math.Abs(Z)<1e10; } }
}
internal class Camera {
    public V3 Position; public double Pitch,Yaw,Roll,Fov;
    public bool Valid { get { return Position.Valid && Fov>5 && Fov<175 && !double.IsNaN(Pitch+Yaw+Roll) && Math.Abs(Pitch)<1e6 && Math.Abs(Yaw)<1e6 && Math.Abs(Roll)<1e6; } }
    public bool Project(V3 world,int width,int height,out PointF screen,out double depth) {
        double r=Math.PI/180,p=Pitch*r,y=Yaw*r,rl=Roll*r;
        double sp=Math.Sin(p),cp=Math.Cos(p),sy=Math.Sin(y),cy=Math.Cos(y),sr=Math.Sin(rl),cr=Math.Cos(rl);
        V3 forward=new V3(cp*cy,cp*sy,sp);
        V3 right=new V3(sr*sp*cy-cr*sy,sr*sp*sy+cr*cy,-sr*cp);
        V3 up=new V3(-(cr*sp*cy+sr*sy),cy*sr-cr*sp*sy,cr*cp);
        V3 d=world-Position; depth=d.Dot(forward);screen=PointF.Empty;
        if(!Valid || !world.Valid || depth<1) return false;
        double scale=width*0.5/Math.Tan(Fov*r*0.5);
        double x=width*0.5+d.Dot(right)*scale/depth,y2=height*0.5-d.Dot(up)*scale/depth;
        if(double.IsNaN(x+y2)||double.IsInfinity(x+y2)) return false;
        screen=new PointF((float)x,(float)y2);return x>=-80 && x<=width+80 && y2>=-80 && y2<=height+80;
    }
}
internal class Resource {
    public ulong Actor,Root,Class; public int Index; public V3 Position;
    public string ClassName,Label,Category; public double Distance;
}
internal class Teammate {
    public ulong Pawn,Root; public V3 Position; public double Distance;
    public string Name,Controller,PlayerState;
}
internal class MapPoint {
    public V3 Position;
    public string ClassName,Label,Category;
}
#pragma warning disable 0649
internal class Poi {
    public string Name,Category;
    public double X,Y,Z;
}
internal class PoiFile {
    public Poi[] Pois=new Poi[0];
}
internal class MapRegion {
    public string Name,Color;
    public double[] Points=new double[0];
}
internal class RegionFile {
    public MapRegion[] Regions=new MapRegion[0];
}
internal class InventoryInfo {
    public ulong Ptr,Outer;
    public string Name,Class,OuterName,OuterClass;
    public bool HasInventoryId,HasMaxItems;
    public int InventoryId,MaxItems;
    public string Fields;
}
#pragma warning restore 0649
internal class Frame {
    public DateTime Time=DateTime.UtcNow; public Camera Camera; public V3 Player;
    public Resource[] Resources=new Resource[0]; public int Actors,Levels,ScanMs,FilteredGathered,FilteredHidden,FilteredOpened,FilteredEmpty,FilteredUsed,FilteredUnlocked,UnlockedBlueprints;
    public Teammate[] Teammates=new Teammate[0];
    public int BackpackCapacity,BackpackContainerCapacity,BackpackTarget;
    public string BackpackStatus="";
    public float PlayerHealth,PlayerMaxHealth,PlayerOxygen,PlayerMaxOxygen,PlayerFood,PlayerWater;
    public bool GodMode,NoFoodDrain,NoWaterDrain,NoOxygenDrain,NoSuffocation,InfiniteBattery;
    public int EnergyObjects;
    public string AttributeStatus="",BatteryStatus="";
    public string VisualStatus="视觉增强未启用";
    public int VisualTargets,VisualWrites,VisualFailures;
    public string CraftStatus="免材料合成未启用",PickupStatus="拾取倍率未启用";
    public int PickupHits,PickupLastBefore,PickupLastAfter,PickupResourceTypes;
    public bool CraftApplied,PickupApplied;
    public string MovementStatus="移动与冲刺未启用";
    public bool MoveSpeedApplied,DashDistanceApplied,DashNoCooldownApplied;
    public int MovementTargets;
    public string LongArmStatus="长臂猿未启用";
    public bool LongArmApplied;
    public int LongArmTargets;
    public string AutoPickupStatus="自动拾取未启用";
    public bool AutoPickupApplied;
    public int AutoPickupCount;
    public string AutoPickupTarget="";
    public string Status="等待游戏"; public int Pid; public IntPtr Window;
}
internal static class TechFilter {
    // Tokens that are part of asset naming, not part of the blueprint identity.
    static readonly HashSet<string> Structural=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"da","bp","c","the","and","of","recipe","constructdata","scandata"};
    // Tokens that describe the container (fragment/tools/databox...) rather than the blueprint.
    static readonly HashSet<string> TypeTokens=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"tools","tool","fragment","fragments","databox","blueprint","tech","scannable","scan","data","bioprint","item","items","part","parts","component","components","storygoal","basepiece"};
    static void Flush(List<string> tokens,StringBuilder sb){if(sb.Length==0)return;tokens.Add(sb.ToString());sb.Length=0;}
    internal static List<string> OrderedTokens(string name) {
        List<string> tokens=new List<string>();
        if(string.IsNullOrEmpty(name))return tokens;
        StringBuilder sb=new StringBuilder();char prev='\0';
        foreach(char ch in name) {
            bool alnum=(ch>='A'&&ch<='Z')||(ch>='a'&&ch<='z')||(ch>='0'&&ch<='9');
            if(!alnum){Flush(tokens,sb);prev=ch;continue;}
            bool upper=ch>='A'&&ch<='Z';
            bool prevLower=(prev>='a'&&prev<='z')||(prev>='0'&&prev<='9');
            if(upper&&prevLower)Flush(tokens,sb);
            sb.Append(char.ToLowerInvariant(ch));prev=ch;
        }
        Flush(tokens,sb);
        return tokens;
    }
    // Blueprint signature: camel-case aware tokens, container words removed, concatenated in source order.
    // "DA_BioBedRecipe" -> "biobed", "BP_Tadpole_Fragment_01_C" -> "tadpole", "DA_Tools_Flashlight_ScanData" -> "flashlight".
    internal static string Signature(string name) {
        if(string.IsNullOrEmpty(name))return "";
        StringBuilder sb=new StringBuilder();
        foreach(string t in OrderedTokens(name)) {
            if(t.Length<3||Structural.Contains(t)||TypeTokens.Contains(t)||t.All(char.IsDigit))continue;
            sb.Append(t);
        }
        return sb.ToString();
    }
    internal static bool IsUnlocked(string className,string scanData,HashSet<string> unlocked) {
        if(unlocked==null||unlocked.Count==0)return false;
        string signature=Signature(className);
        if(signature.Length>=4&&unlocked.Contains(signature))return true;
        signature=Signature(scanData);
        return signature.Length>=4&&unlocked.Contains(signature);
    }
}
internal static class Catalog {
    internal static readonly string[] Groups={"ore","plant","tech","organic","other"};
    internal static string Group(string cat){return cat=="metal"||cat=="mineral"?"ore":cat;}
    internal static string Form(string cls){
        string n=cls.ToLowerInvariant();string cat=Group(Category(cls));
        if(cat=="ore") {
            if(n.Contains("resourcedeposit")||n.Contains("resourcecluster"))return "large";
            if(n.Contains("resourcenode")||n.Contains("drillable")||(n.Contains("worldpop2")&&n.Contains("node")))return "medium";
            return "small";
        }
        return "items";
    }
    internal static string FormLabel(string form){return form=="small"?"小矿 / 散落物":form=="medium"?"中矿 / 资源节点":form=="large"?"大矿脉 / 矿床":"独立物品";}
    internal static string FormKey(string cls){return Group(Category(cls))+":"+Form(cls);}
    internal static string ItemLabel(string cls){string name=Label(cls);if(Group(Category(cls))=="ore")return name+(cls.IndexOf("WorldPopSpawned",StringComparison.OrdinalIgnoreCase)>=0?" · 自然散矿":cls.IndexOf("ResourceNode",StringComparison.OrdinalIgnoreCase)>=0?" · 中矿":cls.IndexOf("ResourceDeposit",StringComparison.OrdinalIgnoreCase)>=0?" · 大矿脉":" · 散落物");return name;}
    internal static bool Allowed(Resource a,Settings s){return s.CategoryEnabled(a.Category)&&!s.HiddenForms.Contains(FormKey(a.ClassName))&&!s.HiddenClasses.Contains(a.ClassName,StringComparer.OrdinalIgnoreCase);}
    internal static readonly string[][] Labels={
        new[]{"ClamthuluResource_Respawning_Lithium","蛤蜊再生锂矿"},new[]{"ClamthuluResource_Respawning_TarGraphene","蛤蜊再生焦油石墨烯"},new[]{"Titanium_New","钛（新版）"},new[]{"TarGraphene","焦油石墨烯"},new[]{"LithiumPearl","锂珍珠"},new[]{"AxumRebar","阿克苏姆钢筋"},new[]{"DeepRootResonatableResource","深层根共振矿"},new[]{"MetalFarmSeed","金属农场种子"},new[]{"PentResource","五角资源"},new[]{"Nrtv_QuartzChip","石英芯片"},
        new[]{"AcidSacBurp","酸囊喷发"},new[]{"AcidSacNew","酸囊（新生）"},new[]{"IgnisCoil","灼热线圈"},new[]{"IngisCoil","灼热线圈"},new[]{"PearlClamthuluPrototype","蛤蜊珍珠矿"},
        new[]{"AcidAnemone_MedigelSac","酸海葵医疗囊"},new[]{"AcidAnemoneFruit","酸海葵果"},new[]{"AcidAnemone","酸海葵"},new[]{"BioMass","生物质块"},new[]{"CabbageShootroot","卷心菜根果"},new[]{"CascadingKelp","垂枝海带"},new[]{"CharismaticSlime","魅力史莱姆"},new[]{"CollectorCurio","收藏奇物"},new[]{"ConduitCrystal","导管晶体"},new[]{"CrabFeces","蟹粪"},new[]{"EyeballSponge","眼球海绵"},new[]{"FeelerTree","触须树"},new[]{"Fordite","福特矿"},new[]{"GlowLettuce","发光生菜"},new[]{"HydraulicBulb","水力球"},new[]{"JellyRing","水母环"},new[]{"LuciferRotsac","路西法腐果"},new[]{"NecroleiCystFruit","死灵囊果"},new[]{"NecroleiEggCage","死灵卵笼"},new[]{"NecroleiEgg","死灵卵"},new[]{"Pigment_Pterins","蝶呤色素"},new[]{"PlantPaddle","桨叶植物"},new[]{"SmoothCactus","光滑仙人掌"},new[]{"SlugOoze","蛞蝓黏液"},new[]{"CausticLyeSac","腐蚀碱囊"},new[]{"Mega_Methane_Clathrate","大型甲烷水合物"},new[]{"MethaneClathrate","甲烷水合物"},new[]{"AcidSacResource","酸囊"},new[]{"ShellPiece","贝壳碎片"},new[]{"PowderedShell","贝壳粉"},new[]{"PrismaticShellPiece","棱晶贝壳"},new[]{"Shell","贝壳"},new[]{"MetalSalvage","金属残骸"},new[]{"FerrofluidCrystal","铁磁流体晶体"},new[]{"LithiumGrains","锂粒"},new[]{"RawOre","原矿"},new[]{"SilicaDust","硅尘"},new[]{"Strontium","锶"},new[]{"Tungsten","钨"},new[]{"Unobtanium","难得素"},new[]{"OysterRaionNodule","牡蛎矿瘤"},new[]{"CoralAnemoneWavy","波浪海葵珊瑚"},new[]{"CoralClump","珊瑚丛"},new[]{"CherimoyaRotsac_Cage","樱桃果腐囊"},new[]{"CherimoyaRotsac","樱桃果"},new[]{"AxumBioprintCulture_Cage","生物打印培养笼"},new[]{"AxumBioprintCulture","生物打印培养物"},new[]{"Freesia_CuttableRegrowingFlower","小苍兰花"},new[]{"Freesia","小苍兰"},new[]{"AH_Anemone_Tower","海葵塔"},new[]{"AH_Anemone_Dead","枯死海葵"},new[]{"AH_Anemone_Solo_04a","独株海葵"},new[]{"AH_Anemone_Solo_05a","独株海葵"},new[]{"AH_Anemone_Solo","海葵"},new[]{"BO_GlowShroom","发光蘑菇"},new[]{"CG_BulbFlower","球茎花"},new[]{"Tendril_Strong","强韧藤蔓"},new[]{"Tendril_Mild","温和藤蔓"},new[]{"Tendril_Base","藤蔓"},
        new[]{"AmberEyedKelp_Adult","成年琥珀眼海带"},new[]{"AmberEyedKelp_Juvenile","幼年琥珀眼海带"},new[]{"AmbereyedKelp_Core","琥珀眼海带核心"},new[]{"AmberEyedKelp","琥珀眼海带"},new[]{"TummyBulb","肚形球茎"},new[]{"PomePlant","梨果植物"},new[]{"TallKelp","高海带"},new[]{"GreenshinePillar_Fruits","绿光柱果实"},new[]{"CoralDonutStack","珊瑚甜甜圈堆"},new[]{"CoralGrowthAssembly","珊瑚生长簇"},new[]{"MegajellyBell","巨型水母钟"},new[]{"FlatTop","平顶草"},new[]{"Frondy","叶状植物"},new[]{"WallLantern","壁灯草"},new[]{"SpikeyPufferPipes","多刺河豚管"},new[]{"CavePumpkinPod","洞穴南瓜荚"},new[]{"WitchHand","巫手植物"},new[]{"HealthyAdultAngelComb","成年天使梳"},new[]{"AngelComb","天使梳"},
        new[]{"Troilite","陨硫铁"},new[]{"NeedleSharkNeedles","针鲨棘刺"},new[]{"CoralCabbage","珊瑚白菜"},new[]{"CoralSeaWhip","海鞭珊瑚"},new[]{"CoralLettuce","珊瑚生菜"},new[]{"CoralWafer","珊瑚薄片"},new[]{"PlateCoral","板珊瑚"},new[]{"CoralPad","珊瑚垫"},new[]{"FeatherKelp","羽状海带"},new[]{"Tallshroom","高蘑菇"},new[]{"OxygenPlant","氧气草"},new[]{"PlantAirSac","植物气囊"},new[]{"InstablePlant","不稳定植物"},new[]{"CavePlantTendrils","洞穴植物藤蔓"},new[]{"PlateauPetals","高原花瓣"},new[]{"DeepwingBrooderEgg","深翼孵化卵"},
        new[]{"MineralizedWaterTablet","矿化水片"},new[]{"GatewayCrystal","门晶"},new[]{"PlantMatter","植物材料"},new[]{"Titanium","钛"},new[]{"Copper","铜"},new[]{"Quartz","石英"},new[]{"Silver","银"},new[]{"Gold","金"},new[]{"Lead","铅"},new[]{"Lithium","锂"},new[]{"Diamond","钻石"},new[]{"Ruby","红宝石"},new[]{"Salt","盐"},new[]{"Sulfur","硫磺"},new[]{"Nickel","镍"},new[]{"Magnetite","磁铁矿"},new[]{"Kyanite","蓝晶石"},new[]{"Uraninite","铀矿"},new[]{"Fulgurite","雷击石"},new[]{"Celestine","天青石"},new[]{"Atacamite","氯铜矿"},new[]{"AcidSac","酸囊"},new[]{"Fragment","科技碎片"},new[]{"Databox","数据箱"},new[]{"Bioprint","生物打印"},new[]{"Battery","电池"},new[]{"Coral","珊瑚"},new[]{"Creepvine","海藤"},new[]{"Kelp","海藻"},new[]{"Seed","种子"},new[]{"Crystal","水晶"},new[]{"Egg","生物蛋"}
    };
    static readonly string[] Excluded={"scatterer","player","character","controller","camera","trigger","volume","light","fog","postprocess","audio","emitter","widget","hud","ocean","sky","spline","navmesh","landscape","staticmeshactor","decal","particle","worldsettings","gamemode","gamestate","playerstate","pawn_","worldpopproxy","blockout","blueprintgeneratedclass","dome","debris","supercoral","teratoma","mother","thermal","solar","reactor","crab","hologram","ghost","notify","debug","test","baseclass","proxy","spawner","deprecated","scanfiltertagged","destructible","physicsactor","parent","basepickup","biomod","resourceoverflow","jellyfisher","needlershark"};
    static readonly string[] Matched={"ignis","ingis","resource","pickup","harvest","deposit","mineral","crystal","egg","fragment","databox","crate","supply","worldpopspawned","methane","clathrate","fulgurite","bioprint","oyster","cherimoya","graphene","celestine","atacamite","farmable","collectible","salt","regrowableplant","fruit","rotsac","cactus","lettuce","tree","anemone","slime","feces","sponge","biomass","pigment","sac","jelly","bulb","paddle","curio","conduit","deeproot","ferrofluid","strontium","tungsten","unobtanium","rawore","silica","shell","rebar","salvage","gateway","pent"};
    static readonly string[] PlantWords={"ignis","ingis","flattop","frondy","walllantern","pufferpipes","pumpkinpod","witchhand","angelcomb","coral","kelp","creepvine","plant","shroom","freesia","algae","tendril","airsac","seed","petal","cabbage","cactus","lettuce","tree","anemone","fruit","rotsac","bulb","paddle"};
    static readonly string[] WorldAssetMarkers={
        "/Blueprints/World/ResourceDeposits/","/Blueprints/World/ResourceNode/",
        "/Blueprints/World/Interactive/OxygenPlant/","/Blueprints/World/Interactive/InstablePlant/",
        "/Blueprints/Resources/","/Blueprints/Environment/Generic/",
        "/Art/Environment/Biome/Generic/Corals/Blueprints/","/Art/Environment/Biome/Generic/Foliage/Blueprints/",
        "/Art/Environment/Biome/Generic/Prefabs/Resources/","/Art/Environment/Biome/Generic/Prefabs/CoralClumps/",
        "/Art/Environment/Biome/SparsePlains/Organic/","/Art/Environment/Biome/Generic/Organic/",
        "/Art/Environment/Biome/CoralGarden/Prefabs/Coral/","/Art/Environment/Biome/CoralGarden/Prefabs/Domes/Blueprints/",
        "/Art/Environment/Biome/JellyPlateaus/Organic/","/Art/Environment/TechAssets/PCG_Resources/SpecialCaseJackpots/",
        "/Blueprints/Environment/AnemoneHills/","/Blueprints/NarrativeBPs/POIs/",
        "/OvergrownRuins/Organic/Blueprints/BP_WitchHand","/SparsePlains/PCG/BP_PCG_CavePumpkinPod",
        "/Blueprints/Blight/BP_AngelComb","/Blueprints/Blight/BP_HealthyAdultAngelComb",
        "/Blueprints/World/Interactive/Tendril/","/Blueprints/World/Interactive/AcidSac/","/Blueprints/World/Interactive/IgnisCoil/",
        "/Prototypes/Clamthulu/BP_ResourceNode_PearlClamthuluPrototype",
        "/Prototyping/Resources/"
    };
    static readonly string[] ManifestItemAllow={"BP_WorldPopSpawned","BP_PentResource","BP_PlantMatter","BP_DeepwingBrooderEggItem","BP_PlateCoralItem","BP_AcidSacResource","BP_HydraulicBulb","BP_NecroleiEgg_Item","BP_LuciferRotsac"};
    internal static bool ManifestAssetAllowed(string assetPath,string stem) {
        if(string.IsNullOrEmpty(assetPath)||string.IsNullOrEmpty(stem))return false;
        string p=assetPath.Replace('\\','/');string n=stem.ToLowerInvariant();
        if(!n.StartsWith("bp_",StringComparison.Ordinal))return false;
        if(p.IndexOf("/Deprecated/",StringComparison.OrdinalIgnoreCase)>=0)return false;
        bool items=p.IndexOf("/Blueprints/Items/Resources/",StringComparison.OrdinalIgnoreCase)>=0;
        if(items&&!ManifestItemAllow.Any(a=>stem.StartsWith(a,StringComparison.OrdinalIgnoreCase)))return false;
        if(!items&&!WorldAssetMarkers.Any(m=>p.IndexOf(m,StringComparison.OrdinalIgnoreCase)>=0))return false;
        if(n.EndsWith("base",StringComparison.Ordinal)||n.EndsWith("_baseplant",StringComparison.Ordinal)||n.EndsWith("_parent",StringComparison.Ordinal)||n.Contains("spawner"))return false;
        if(n=="bp_plantpaddle"||n=="bp_oxygenbubble"||n=="bp_techsitemarker"||n=="bp_zap_area"||n=="bp_hurtcloudexplosion")return false;
        return IsResource(stem+"_C");
    }
    internal static int AddManifestClasses(string gameExe,HashSet<string> set) {
        if(string.IsNullOrEmpty(gameExe)||set==null)return 0;
        string dir=Path.GetDirectoryName(gameExe);
        if(string.IsNullOrEmpty(dir))return 0;
        string manifest=null;
        for(int i=0;i<6&&!string.IsNullOrEmpty(dir);i++) {
            string candidate=Path.Combine(dir,"Manifest_UFSFiles_Win64.txt");
            if(File.Exists(candidate)){manifest=candidate;break;}
            dir=Path.GetDirectoryName(dir);
        }
        if(manifest==null)return 0;
        int added=0;
        foreach(string line in File.ReadLines(manifest)) {
            int tab=line.IndexOf('\t');string asset=tab>=0?line.Substring(0,tab):line;
            if(!asset.EndsWith(".uasset",StringComparison.OrdinalIgnoreCase))continue;
            string stem=Path.GetFileNameWithoutExtension(asset);
            if(!ManifestAssetAllowed(asset,stem))continue;
            if(set.Add(stem+"_C"))added++;
        }
        return added;
    }
    internal static bool IsResource(string name) {
        string n=name.ToLowerInvariant();if(n.Contains("worldsupplylocker"))return true;
        if(IsTechSite(name))return true;
        if(Excluded.Any(n.Contains))return false;
        if(Matched.Any(n.Contains)||n.Contains("worldpop2")||n.Contains("drillable")||n.Contains("troilite")||n.Contains("needle"))return true;
        return n.StartsWith("bp_") && PlantWords.Any(n.Contains);
    }
    internal static readonly string[] TechSiteWords={"biolab","dnaboard","dnabank","upgradestation","enhancestation","upgradeterminal"};
    internal static bool IsTechSite(string name) {
        if(string.IsNullOrEmpty(name))return false;
        string n=name.ToLowerInvariant();
        if(n.Contains("default__")||n.Contains("widget")||n.Contains("buttonstyle")||n.Contains("anim")||n.Contains("_uaid")||n.StartsWith("abp_")||n.StartsWith("wbp_"))return false;
        return TechSiteWords.Any(n.Contains);
    }
    internal static string Label(string name) {
        if(name.IndexOf("WorldSupplyLocker",StringComparison.OrdinalIgnoreCase)>=0)return "野生储存箱子";
        if(name.IndexOf("SupplyCrate",StringComparison.OrdinalIgnoreCase)>=0)return "野生箱子";
        if(IsTechSite(name)) {
            if(name.ToLowerInvariant().Contains("biolab"))return "生物实验室";
            if(name.ToLowerInvariant().Contains("upgradeterminal"))return "玩家升级台";
            return "科技升级装置";
        }
        string n=name.ToLowerInvariant();foreach(string[] p in Labels) if(n.Contains(p[0].ToLowerInvariant())) return p[1];
        return name.Replace("BP_","").Replace("WorldPopSpawned","").Replace("ResourceNode_","").Replace("_C","").Replace("_"," ");
    }
    internal static string Category(string name) {
        string n=name.ToLowerInvariant();
        if(IsTechSite(name))return "tech";
        if(new[]{"titanium","copper","silver","gold","lead","nickel","metal","steel","rebar","strontium","tungsten"}.Any(n.Contains))return "metal";
        if(new[]{"quartz","crystal","diamond","ruby","lithium","salt","sulfur","magnetite","kyanite","celestine","atacamite","fulgurite","graphene","uraninite","troilite","methane","clathrate","ferrofluid","unobtanium","rawore","silica","deeproot","fordite","pearl"}.Any(n.Contains))return "mineral";
        if(new[]{"fragment","databox","bioprint","blueprint","tech","circuit"}.Any(n.Contains))return "tech";
        if(new[]{"plant","coral","kelp","creepvine","seed","cherimoya","fruit","shroom","freesia","algae","petal","tendril","airsac","cabbage","cactus","lettuce","tree","anemone","rotsac","bulb","paddle","ignis","ingis","flattop","frondy","walllantern","pufferpipes","pumpkinpod","witchhand","angelcomb"}.Any(n.Contains))return "plant";
        if(new[]{"egg","oyster","acid","organic","fish","needle","slug","shell","slime","feces","sponge","biomass","pigment","jelly","sac"}.Any(n.Contains))return "organic";
        return "other";
    }
    internal static Color ColorFor(string cat) { switch(cat) {case "metal":return Color.FromArgb(255,196,102);case "mineral":return Color.FromArgb(92,218,255);case "plant":return Color.FromArgb(129,230,158);case "tech":return Color.FromArgb(185,163,255);case "organic":return Color.FromArgb(255,150,174);default:return Color.FromArgb(224,228,234);} }
    internal static string CategoryLabel(string c) { switch(c) {case "ore":return "矿物与金属";case "metal":return "矿物与金属";case "mineral":return "矿物与金属";case "plant":return "植物";case "tech":return "科技";case "organic":return "生物材料";default:return "其他";} }
    internal static Rule MatchingRule(Resource a,Settings settings) {
        string text=a.ClassName+" "+a.Label;
        return settings.Rules.FirstOrDefault(r=>r.Enabled && r.Keyword.Length>0 && r.Keyword.Split(new[]{',',';','，'},StringSplitOptions.RemoveEmptyEntries).Any(k=>k.Trim().Length>0 && text.IndexOf(k.Trim(),StringComparison.OrdinalIgnoreCase)>=0));
    }
    internal static Rule SiteRule(Settings settings) {
        return settings.Rules.FirstOrDefault(r=>r!=null&&r.Enabled&&(r.Keyword=="BP_BioLab"||r.Keyword=="BioLab")&&r.Label=="生物实验室");
    }
}
}
