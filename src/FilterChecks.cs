using System;
using System.Drawing;
using System.Linq;

namespace SN2ESP {
internal static class FilterChecks {
    static void Check(bool condition,string message){if(!condition)throw new Exception("Filter regression: "+message);}
    internal static void Run(){
        Settings s=new Settings{MaxDistance=2000,AvoidOverlap=false};
        string[] names={"BP_WorldPopSpawnedCopper_C","BP_ResourceNode_Copper_C","BP_ResourceDeposit_Copper_C","BP_WorldPopSpawnedQuartz_C","BP_RegrowablePlant_C"};
        Resource[] items=names.Select((n,i)=>new Resource{ClassName=n,Category=Catalog.Category(n),Label=Catalog.Label(n),Position=new V3(1000,i*80,0),Distance=10}).ToArray();
        Frame f=new Frame{Camera=new Camera{Fov=90},Resources=items};s.Rules.Add(new Rule("Copper,Quartz,Plant","custom","#00FFFF"));
        using(Bitmap b=new Bitmap(1000,700))using(Graphics g=Graphics.FromImage(b))using(Painter p=new Painter()){
            Action<int,string> draw=delegate(int expected,string reason){f.Time=DateTime.UtcNow;p.Draw(g,1000,700,f,s,false);Check(p.Visible==expected,reason+" expected="+expected+" actual="+p.Visible);};
            s.Ores=false;s.Plants=false;draw(0,"rules respect category OFF");
            s.Ores=true;draw(4,"unified ore category ON");
            s.HiddenForms.Add("ore:small");draw(2,"small ore type OFF");
            s.HiddenForms.Clear();s.HiddenClasses.Add(names[0]);draw(3,"single copper item OFF leaves other sizes and quartz");
            s.HiddenClasses.Add(names[1]);draw(2,"medium copper independent");
            s.HiddenClasses.Add(names[2]);draw(1,"large copper independent");
            s.Ores=false;s.Plants=true;draw(1,"plant category independent despite matching custom rule");
            s.HiddenClasses.Add(names[4]);draw(0,"plant individual OFF");
        }
        Settings old=Files.Json.Deserialize<Settings>("{\"Version\":1,\"Metals\":false,\"Minerals\":false,\"Rules\":[{\"Enabled\":true,\"Keyword\":\"Copper\"}]}");old.Clamp();Check(old.Ores&&old.Version==3,"legacy rule migration");old.Ores=false;old.Clamp();Check(!old.Ores,"OFF persists after migration");
        Check(Catalog.Form(names[0])=="small"&&Catalog.Form(names[1])=="medium"&&Catalog.Form(names[2])=="large","class-specific ore types");
        Check(Catalog.Label("BP_SupplyCrate_C")=="野生箱子"&&Catalog.ItemLabel("BP_SupplyCrate_C")=="野生箱子","crate name in menu and markers");
        Check(Catalog.Label("BP_SupplyCrate_Gold_C")=="野生箱子","crate name takes precedence over contents");
        Check(Catalog.Label("BP_WorldSupplyLocker_C")=="野生储存箱子"&&Catalog.Label("BP_WorldSupplyLocker_Blighted_C")=="野生储存箱子","locker name in menu and markers");
        Check(Catalog.IsTechSite("BP_BioLab_C")&&Catalog.IsTechSite("BP_BioLab_Site1_C")&&!Catalog.IsTechSite("WBP_BioLabScreen_C")&&!Catalog.IsTechSite("BP_BioLab_UAID_TEST"),"biolab tech site detection");
        Check(Catalog.IsTechSite("BP_UpgradeTerminal_C")&&Catalog.Label("BP_UpgradeTerminal_C")=="玩家升级台"&&Catalog.Category("BP_UpgradeTerminal_C")=="tech","upgrade terminal tech site");
        Check(Catalog.IsResource("BP_BioLab_C")&&Catalog.IsResource("BP_BioLab_Site1_C"),"biolab buildings are resources");
        Check(Catalog.Category("BP_BioLab_C")=="tech"&&Catalog.Label("BP_BioLab_C")=="生物实验室","biolab category and label");
        Check(Catalog.Form("BP_ResourceDeposit_Troilite_C")=="large"&&Catalog.Form("BP_ResourceNode_Salt_C")=="medium"&&Catalog.Form("BP_WorldPopSpawnedAtacamiteLoose_C")=="small","world catalog ore forms");
        Check(Catalog.IsResource("BP_PlantAirSac_01a_C")&&Catalog.IsResource("BP_CoralCabbage_01a_C"),"world catalog plants are resources");
        Check(!Catalog.IsResource("BP_CoralDomeMedium_01a_C")&&!Catalog.IsResource("BP_SuperCoral_Cluster_01c_Base_C"),"world catalog excludes decorative coral structures");
        Check(Catalog.Category("Troilite")=="mineral"&&Catalog.Category("CoralCabbage")=="plant"&&Catalog.Category("NeedleSharkNeedles")=="organic","world catalog categories");
        Check(Catalog.Label("BP_ResourceDeposit_TarGraphene_C")=="焦油石墨烯"&&Catalog.Label("BP_ResourceDeposit_LithiumPearl_ClamthuluOnly_C")=="锂珍珠"&&Catalog.Label("BP_CoralCabbage_03d_C")=="珊瑚白菜","world catalog Chinese labels");
        Check(Catalog.ManifestAssetAllowed("Subnautica2/Content/Blueprints/World/ResourceDeposits/BP_ResourceDeposit_TarGraphene.uasset","BP_ResourceDeposit_TarGraphene"),"manifest accepts world deposit");
        Check(Catalog.ManifestAssetAllowed("Subnautica2/Content/Art/Environment/Biome/Generic/Corals/Blueprints/BP_CoralCabbage_03d.uasset","BP_CoralCabbage_03d"),"manifest accepts plant asset");
        Check(!Catalog.ManifestAssetAllowed("Subnautica2/Content/Blueprints/Items/Resources/BP_TitaniumIngot.uasset","BP_TitaniumIngot"),"manifest rejects crafted item");
        Check(!Catalog.ManifestAssetAllowed("Subnautica2/Content/Blueprints/World/ResourceDeposits/BP_ResourceDeposit_TarGraphene_ScanFilterTagged.uasset","BP_ResourceDeposit_TarGraphene_ScanFilterTagged"),"manifest rejects scan-filter duplicate");
        Check(Catalog.IsResource("BP_AmberEyedKelp_Adult_01a_C")&&Catalog.IsResource("BP_TummyBulb_01a_C")&&Catalog.IsResource("BP_PomePlant_01a_C"),"SparsePlains organic plants are resources");
        Check(Catalog.IsResource("BP_CG_CoralWafers_02b_C")&&Catalog.IsResource("BP_AH_Anemone_Tower_Large_02_C")&&Catalog.IsResource("BP_Tendril_Strong_C"),"CoralGarden/AnemoneHills/Tendril plants are resources");
        Check(Catalog.IsResource("BP_ClamthuluResource_Respawning_Lithium_C")&&Catalog.Category("PearlClamthuluPrototype")=="mineral","Clamthulu jackpot and pearl node are mineral");
        Check(Catalog.Category("IgnisCoil")=="plant"&&Catalog.Category("AcidSacBurp")=="organic","IgnisCoil plant and acid sac organic categories");
        Check(Catalog.Label("BP_AmberEyedKelp_Adult_01a_C")=="成年琥珀眼海带"&&Catalog.Label("BP_TummyBulb_01a_C")=="肚形球茎"&&Catalog.Label("BP_CG_MegajellyBell_01a_C")=="巨型水母钟","new world plant Chinese labels");
        Check(Catalog.Label("BP_ClamthuluResource_Respawning_TarGraphene_C")=="蛤蜊再生焦油石墨烯"&&Catalog.Label("BP_ClamthuluResource_Respawning_Lithium_C")=="蛤蜊再生锂矿","Clamthulu jackpot labels beat generic ore names");
        Check(Catalog.ManifestAssetAllowed("Subnautica2/Content/Art/Environment/Biome/SparsePlains/Organic/BP_TummyBulb_01a.uasset","BP_TummyBulb_01a"),"manifest accepts SparsePlains plant");
        Check(Catalog.ManifestAssetAllowed("Subnautica2/Content/Blueprints/Environment/AnemoneHills/BP_AH_Anemone_Tower_Large_02.uasset","BP_AH_Anemone_Tower_Large_02"),"manifest accepts AnemoneHills plant");
        Check(Catalog.ManifestAssetAllowed("Subnautica2/Content/Art/Environment/TechAssets/PCG_Resources/SpecialCaseJackpots/BP_ClamthuluResource_Respawning_Lithium.uasset","BP_ClamthuluResource_Respawning_Lithium"),"manifest accepts Clamthulu jackpot");
        Check(!Catalog.ManifestAssetAllowed("Subnautica2/Content/Art/Environment/TechAssets/PCG_Resources/SpecialCaseJackpots/BP_PCG_BRScatterer_Jackpot_Special_FreesiaAroundFlatTops.uasset","BP_PCG_BRScatterer_Jackpot_Special_FreesiaAroundFlatTops"),"manifest rejects PCG scatterer");
        Check(!Catalog.ManifestAssetAllowed("Subnautica2/Content/Art/Environment/Biome/CoralGarden/Prefabs/Domes/Blueprints/BP_CG_CoralDomeMedium_01a.uasset","BP_CG_CoralDomeMedium_01a"),"manifest rejects coral dome decor");
        Check(TechFilter.Signature("BP_Tadpole_Fragment_01_C")=="tadpole","tech signature drops container words");
        Check(TechFilter.Signature("DA_BioBedRecipe")=="biobed"&&TechFilter.Signature("BP_BiobedFragmentA_Scan_C")=="biobed","camel case merges across BioBed");
        Check(TechFilter.Signature("DA_Tools_Flashlight_ScanData")=="flashlight","scan data keeps blueprint identity only");
        var unlocked=new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase){"tadpole","flashlight"};
        Check(TechFilter.IsUnlocked("BP_Tadpole_Fragment_01_C",null,unlocked),"tadpole fragments hide when Tadpole recipe unlocked");
        Check(TechFilter.IsUnlocked("BP_Flashlight_Scan_C","DA_Tools_Flashlight_ScanData",unlocked),"flashlight scan hides when Flashlight recipe unlocked");
        var onlyFlashlight=new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase){"flashlight"};
        Check(!TechFilter.IsUnlocked("BP_Tadpole_Fragment_01_C",null,onlyFlashlight),"locked Tadpole recipe keeps fragments visible");
        Check(!TechFilter.IsUnlocked("BP_Salvage_Tadpole_01_C",null,unlocked),"salvage parts are not swallowed by the Tadpole recipe");
        var crush=new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase){"tadpolecrushdepthupgrade"};
        Check(!TechFilter.IsUnlocked("BP_Tadpole_Fragment_01_C",null,crush),"upgrade recipe does not hide base fragments");
        Check(Engine.MapCoordinate(-337253.3)&&Engine.MapCoordinate(433396.1)&&!Engine.MapCoordinate(double.NaN)&&!Engine.MapCoordinate(6.0e6),"map coordinates accept world cm and reject NaN/outliers");
        Check(Engine.MapScale(1.0)&&Engine.MapScale(0.95)&&!Engine.MapScale(0)&&!Engine.MapScale(200),"map variant scales accept unit scale and reject zero/outliers");
        Check(Catalog.ColorFor("metal")!=Catalog.ColorFor("mineral")&&Catalog.ColorFor("mineral")!=Catalog.ColorFor("plant"),"map category colors are distinct");
        Settings capacity=new Settings{BackpackCapacity=-5};capacity.Clamp();Check(capacity.BackpackCapacity==0,"backpack capacity clamps below zero");
        capacity.BackpackCapacity=9999;capacity.Clamp();Check(capacity.BackpackCapacity==500,"backpack capacity clamps above 500");
        capacity.BackpackCapacity=60;capacity.BackpackEnabled=true;capacity.Clamp();Check(capacity.BackpackCapacity==60&&capacity.BackpackEnabled,"backpack capacity keeps valid value");
        Files.WriteJson("evidence/filter-regression.json",new{passed=true,checks=new[]{"rule cannot bypass category OFF","unified metal/mineral ON","small ore group OFF","individual class independent across sizes/materials","plant master and item OFF","old settings migration once","master OFF persists","ResourceNode/ResourceDeposit classification","WorldSupplyLocker label","world catalog ore forms","world catalog plants are resources","world catalog excludes decorative coral structures","world catalog categories","world catalog Chinese labels","manifest accepts world deposit","manifest accepts plant asset","manifest rejects crafted item","manifest rejects scan-filter duplicate","SparsePlains organic plants are resources","CoralGarden/AnemoneHills/Tendril plants are resources","Clamthulu jackpot and pearl node are mineral","IgnisCoil plant and acid sac organic categories","new world plant Chinese labels","Clamthulu jackpot labels beat generic ore names","manifest accepts SparsePlains plant","manifest accepts AnemoneHills plant","manifest accepts Clamthulu jackpot","manifest rejects PCG scatterer","manifest rejects coral dome decor","blueprint signature drops container words","camel case merges across BioBed","scan data keeps blueprint identity only","unlocked blueprint hides fragment","locked blueprint keeps fragment","salvage/upgrade names do not false-match","map coordinates accept world cm and reject NaN/outliers","map variant scales accept unit scale and reject zero/outliers","map category colors are distinct","backpack capacity clamp 0..500","backpack capacity keeps valid value"}});
    }
}
}
