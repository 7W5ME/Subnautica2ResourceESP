using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Collections.Generic;

namespace SN2ESP {
internal class Preview:Control {
    internal string Shape="菱形";internal int MarkerSize=14;
    internal Preview(){DoubleBuffered=true;Height=76;Dock=DockStyle.Top;}
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);e.Graphics.Clear(Color.FromArgb(12,25,34));e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        string[] categories={"mineral","plant","tech","organic"};
        for(int i=0;i<categories.Length;i++){
            float x=Width*(i+0.5f)/categories.Length;Painter.DrawMarker(e.Graphics,new PointF(x,27),Shape,Shape=="图标"?Math.Max(18,MarkerSize*1.6f):MarkerSize,Catalog.ColorFor(categories[i]),categories[i],null);
            TextRenderer.DrawText(e.Graphics,Catalog.CategoryLabel(categories[i]),Font,new Rectangle((int)x-45,49,90,20),Color.FromArgb(172,195,207),TextFormatFlags.HorizontalCenter);
        }
    }
}
internal sealed class Menu:Form {
    internal event Action<Settings> Applied;
    internal event Action RescanRequested;
    internal event Action QuitRequested;
    readonly Engine engine;
    Settings current;bool loading;
    bool verifyingVisualUi;
    readonly Panel host=new Panel();
    readonly List<Panel> pages=new List<Panel>();
    int pageIndex;
    readonly List<Button> navButtons=new List<Button>();
    readonly Label sectionTitle=new Label();
    readonly Label status=new Label();
    readonly FlowLayoutPanel general=new FlowLayoutPanel();
    readonly CheckBox enabled=new CheckBox();
    readonly Preview preview=new Preview();
    readonly WorldMap map;
    readonly ComboBox shape=new ComboBox();
    readonly DataGridView rules=new DataGridView();
    readonly TextBox search=new TextBox();
    readonly TreeView resources=new TreeView();
    readonly Dictionary<string,string> knownClasses=new Dictionary<string,string>();
    readonly Label selectionInfo=new Label();
    readonly NumericUpDown backpackCapacity=new NumericUpDown();
    readonly CheckBox backpackEnabled=new CheckBox();
    readonly Label backpackStatus=new Label();
    int backpackPending;DateTime backpackPendingUntil;
    readonly CheckBox godMode=new CheckBox(),noFoodDrain=new CheckBox(),noWaterDrain=new CheckBox(),noOxygenDrain=new CheckBox(),noSuffocation=new CheckBox(),infiniteBattery=new CheckBox();
    readonly Label attributeStatus=new Label();
    readonly CheckBox visualBrighten=new CheckBox(),visualExposure=new CheckBox(),visualClearWater=new CheckBox(),visualNoVignette=new CheckBox(),visualNoMotionBlur=new CheckBox(),visualLowBloom=new CheckBox();
    readonly NumericUpDown visualGamma=new NumericUpDown(),visualExposureBias=new NumericUpDown();
    readonly Label visualStatus=new Label();
    readonly CheckBox noCraftMaterials=new CheckBox(),pickupMultiplierEnabled=new CheckBox();
    readonly NumericUpDown pickupMultiplier=new NumericUpDown();
    readonly Label craftStatus=new Label(),pickupStatus=new Label();
    readonly CheckBox customMoveSpeed=new CheckBox(),customDashDistance=new CheckBox(),dashNoCooldown=new CheckBox();
    readonly NumericUpDown moveSpeed=new NumericUpDown(),dashDistance=new NumericUpDown();
    readonly Label movementStatus=new Label();
    readonly CheckBox longArm=new CheckBox();
    readonly NumericUpDown longArmMeters=new NumericUpDown();
    readonly Label longArmStatus=new Label();
    readonly CheckBox autoPickup=new CheckBox();
    readonly NumericUpDown autoPickupMeters=new NumericUpDown();
    readonly ComboBox autoPickupKey=new ComboBox();
    readonly CheckedListBox autoPickupList=new CheckedListBox();
    readonly Label autoPickupStatus=new Label();
    readonly Dictionary<string,CheckBox> checks=new Dictionary<string,CheckBox>();
    readonly Dictionary<string,NumericUpDown> numbers=new Dictionary<string,NumericUpDown>();
    readonly System.Windows.Forms.Timer statusTimer=new System.Windows.Forms.Timer();
    bool populating;DateTime lastList=DateTime.MinValue;string lastSignature="";
    internal Menu(Engine engine,Settings settings) {
        this.engine=engine;current=settings.Clone();map=new WorldMap(engine,delegate{return current;});
        Text="Subnautica 2  ·  自定义物资 ESP";Font=new Font("Microsoft YaHei UI",9);
        Size=new Size(920,700);MinimumSize=new Size(820,600);StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
        BackColor=Color.FromArgb(12,14,18);ForeColor=Color.FromArgb(235,239,244);TopMost=true;Opacity=.96;
        Panel sidebar=BuildSidebar();
        Panel main=new Panel{Dock=DockStyle.Fill,BackColor=Color.FromArgb(22,24,29),Padding=new Padding(0)};
        Panel header=new Panel{Dock=DockStyle.Top,Height=74,Padding=new Padding(26,13,24,6),BackColor=Color.FromArgb(25,27,32)};
        Label title=new Label{Text="物资标记",Font=new Font(Font.FontFamily,16,FontStyle.Bold),Dock=DockStyle.Top,Height=31,ForeColor=Color.White};header.Controls.Add(title);
        sectionTitle.Text="RESOURCE ESP  /  显示设置";sectionTitle.Dock=DockStyle.Top;sectionTitle.Height=20;sectionTitle.Font=new Font(Font.FontFamily,8.5f);sectionTitle.ForeColor=Color.FromArgb(137,148,161);header.Controls.Add(sectionTitle);
        status.Dock=DockStyle.Bottom;status.Height=19;status.ForeColor=Color.FromArgb(102,191,255);status.Text="正在连接当前存档…";header.Controls.Add(status);
        header.Controls.SetChildIndex(status,0);header.Controls.SetChildIndex(title,2);
        host.Dock=DockStyle.Fill;host.BackColor=Color.FromArgb(22,24,29);host.Padding=new Padding(0);
        Panel display=Page(),mapPage=Page(),list=Page(),custom=Page(),memory=Page(),visual=Page(),pickup=Page();
        foreach(Panel page in new[]{display,mapPage,list,custom,memory,visual,pickup})host.Controls.Add(page);
        BuildDisplay(display);BuildMap(mapPage);BuildResources(list);BuildRules(custom);BuildMemory(memory);BuildVisual(visual);BuildPickupPage(pickup);
        FlowLayoutPanel footer=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=54,Padding=new Padding(24,9,24,8),FlowDirection=FlowDirection.LeftToRight,BackColor=Color.FromArgb(25,27,32)};
        Button hide=Button("收起菜单",delegate{Hide();FocusGame();});hide.Width=120;footer.Controls.Add(hide);
        Button refresh=Button("重新扫描",delegate{if(RescanRequested!=null)RescanRequested();RefreshResources(true);});refresh.Width=110;footer.Controls.Add(refresh);
        Button exit=Button("退出 ESP",delegate{if(QuitRequested!=null)QuitRequested();});exit.Width=100;footer.Controls.Add(exit);
        Label help=new Label{Text="Insert / F6 / F9 菜单   ·   F8 世界地图   ·   F10 开关显示   ·   F7 重新扫描",AutoSize=true,Padding=new Padding(14,7,0,0),ForeColor=Color.FromArgb(129,139,151)};footer.Controls.Add(help);
        main.Controls.Add(host);main.Controls.Add(footer);main.Controls.Add(header);
        main.Controls.SetChildIndex(host,0);
        Controls.Add(main);Controls.Add(sidebar);
        EnableDrag(header);EnableDrag(sidebar);EnableDrag(title);EnableDrag(sectionTitle);
        ShowPage(0);
        LoadSettings();statusTimer.Interval=800;statusTimer.Tick+=delegate{UpdateStatus();if(Visible)RefreshResources(false);};statusTimer.Start();
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();FocusGame();}};
    }
    Panel BuildSidebar(){
        Panel side=new Panel{Dock=DockStyle.Left,Width=190,BackColor=Color.FromArgb(15,17,21),Padding=new Padding(12,16,12,14)};
        Label brand=new Label{Text="SUBNAUTICA 2",Dock=DockStyle.Top,Height=28,Font=new Font(Font.FontFamily,10,FontStyle.Bold),ForeColor=Color.FromArgb(223,231,239),Padding=new Padding(8,0,0,0)};
        Label sub=new Label{Text="RESOURCE ESP",Dock=DockStyle.Top,Height=24,Font=new Font(Font.FontFamily,8),ForeColor=Color.FromArgb(96,177,239),Padding=new Padding(8,0,0,0)};
        Panel spacer=new Panel{Dock=DockStyle.Top,Height=23};
        Panel bottom=new Panel{Dock=DockStyle.Bottom,Height=100,Padding=new Padding(8,11,8,0)};
        Label tip=new Label{Text="Insert / F6 / F9\n打开菜单\nF8  世界地图\nF10  开关物资显示",Dock=DockStyle.Fill,ForeColor=Color.FromArgb(102,112,125),Font=new Font(Font.FontFamily,8),AutoSize=false};bottom.Controls.Add(tip);
        string[] labels={"◈  显示设置","◉  世界地图","▦  物资筛选","✦  自定义规则","⚙  内存功能","☀  视觉增强","◎  自动拾取"};
        for(int i=0;i<labels.Length;i++){
            int index=i;Button b=new Button{Text=labels[i],Tag=index,Height=43,Dock=DockStyle.Top,FlatStyle=FlatStyle.Flat,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(13,0,0,0),Font=new Font(Font.FontFamily,9.5f),BackColor=Color.Transparent,ForeColor=Color.FromArgb(184,193,204),Cursor=Cursors.Hand,TabStop=false};
            b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(31,48,64);b.Click+=delegate{ShowPage(index);};navButtons.Add(b);
        }
        side.Controls.Add(bottom);
        for(int i=navButtons.Count-1;i>=0;i--)side.Controls.Add(navButtons[i]);
        side.Controls.Add(spacer);side.Controls.Add(sub);side.Controls.Add(brand);
        return side;
    }
    Panel Page(){
        Panel page=new Panel{Dock=DockStyle.Fill,BackColor=Color.FromArgb(22,24,29),ForeColor=ForeColor,Padding=new Padding(26,17,26,12),Visible=false};
        pages.Add(page);return page;
    }
    void EnableDrag(Control root){
        bool dragging=false;Point origin=Point.Empty;
        Action<Control> hook=null;
        hook=delegate(Control c){
            c.MouseDown+=delegate(object s,MouseEventArgs e){if(e.Button!=MouseButtons.Left)return;dragging=true;origin=new Point(e.X,e.Y);};
            c.MouseMove+=delegate(object s,MouseEventArgs e){if(!dragging)return;Point p=c.PointToScreen(new Point(e.X,e.Y));Location=new Point(p.X-origin.X,p.Y-origin.Y);};
            c.MouseUp+=delegate{dragging=false;};
            foreach(Control child in c.Controls)hook(child);
        };
        hook(root);
    }
    void ShowPage(int index){
        pageIndex=index;
        for(int i=0;i<pages.Count;i++)pages[i].Visible=i==index;
        UpdateNavigation();
        if(index==1)map.Invalidate();
    }
    void UpdateNavigation(){
        if(navButtons.Count!=pages.Count)return;
        for(int i=0;i<navButtons.Count;i++){
            bool selected=i==pageIndex;Button b=navButtons[i];
            b.BackColor=selected?Color.FromArgb(67,161,239):Color.Transparent;
            b.ForeColor=selected?Color.White:Color.FromArgb(184,193,204);
            b.Font=new Font(Font.FontFamily,9.5f,selected?FontStyle.Bold:FontStyle.Regular);
        }
        string[] names={"RESOURCE ESP  /  显示设置","RESOURCE ESP  /  世界地图","RESOURCE ESP  /  物资筛选","RESOURCE ESP  /  自定义规则","RESOURCE ESP  /  内存功能","RESOURCE ESP  /  视觉增强","RESOURCE ESP  /  自动拾取"};
        sectionTitle.Text=pageIndex>=0&&pageIndex<names.Length?names[pageIndex]:"RESOURCE ESP";
    }
    internal void FocusGame(){Frame f=engine.Latest;if(f.Window!=IntPtr.Zero)Native.Foreground(f.Window,false);}
    static Button Button(string text,EventHandler action){Button b=new Button{Text=text,Height=30,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(30,57,72),ForeColor=Color.FromArgb(225,241,248),Cursor=Cursors.Hand};b.FlatAppearance.BorderColor=Color.FromArgb(55,91,107);b.Click+=action;return b;}
    FlowLayoutPanel Row(string label){FlowLayoutPanel p=new FlowLayoutPanel{Width=650,Height=38,WrapContents=false,Margin=new Padding(0,3,0,3)};p.Controls.Add(new Label{Text=label,Width=165,Height=28,TextAlign=ContentAlignment.MiddleLeft});return p;}
    void Check(string key,string text,bool value){CheckBox cb=new CheckBox{Text=text,Checked=value,AutoSize=true,Margin=new Padding(0,7,24,3)};checks[key]=cb;cb.CheckedChanged+=delegate{if(!loading)CommitGeneral();};}
    void Number(string key,string label,int min,int max,int step){FlowLayoutPanel row=Row(label);NumericUpDown n=new NumericUpDown{Minimum=min,Maximum=max,Increment=step,Width=110,Height=29,BackColor=Color.FromArgb(25,43,55),ForeColor=ForeColor};numbers[key]=n;n.ValueChanged+=delegate{if(!loading)CommitGeneral();};row.Controls.Add(n);general.Controls.Add(row);}
    void BuildDisplay(Panel page){
        general.Dock=DockStyle.Fill;general.FlowDirection=FlowDirection.TopDown;general.WrapContents=false;general.AutoScroll=true;
        enabled.Text="启用物资 ESP";enabled.Font=new Font(Font.FontFamily,11,FontStyle.Bold);enabled.AutoSize=true;enabled.Margin=new Padding(0,6,0,12);enabled.CheckedChanged+=delegate{if(!loading)CommitGeneral();};general.Controls.Add(enabled);
        FlowLayoutPanel row=Row("标记形状");shape.DropDownStyle=ComboBoxStyle.DropDownList;shape.Items.AddRange(new object[]{"点","菱形","图标"});shape.Width=150;shape.SelectedIndexChanged+=delegate{if(!loading)CommitGeneral();};row.Controls.Add(shape);general.Controls.Add(row);
        preview.Width=650;preview.Font=Font;preview.Margin=new Padding(0,0,0,10);general.Controls.Add(preview);
        Number("distance","显示距离（米）",5,2000,10);Number("size","标记大小",3,64,1);Number("font","文字大小",8,24,1);Number("opacity","不透明度（%）",20,100,5);Number("max","最多标记数",1,500,10);Number("refresh","画面刷新（毫秒）",16,100,1);
        Check("labels","物资名称",true);Check("distances","距离数字",true);Check("overlap","减少标记重叠",true);Check("status","状态提示",true);
        FlowLayoutPanel toggles=new FlowLayoutPanel{Width=650,Height=68};foreach(string k in new[]{"labels","distances","overlap","status"})toggles.Controls.Add(checks[k]);general.Controls.Add(toggles);
        general.Controls.Add(new Label{Text="分类总开关 · 关闭后该类全部隐藏（包括自定义规则）",AutoSize=true,Margin=new Padding(0,8,0,5),ForeColor=Color.FromArgb(132,204,215)});
        FlowLayoutPanel cats=new FlowLayoutPanel{Width=650,Height=70};foreach(string c in Catalog.Groups){Check(c,Catalog.CategoryLabel(c),true);cats.Controls.Add(checks[c]);}general.Controls.Add(cats);
        general.Controls.Add(new Label{Text="物资筛选中可分别开关小矿、中矿、大矿脉及每一种物品。F10 开关显示。",AutoSize=true,ForeColor=Color.FromArgb(146,171,186),Margin=new Padding(0,10,0,0)});
        page.Controls.Add(general);
    }
    void BuildMap(Panel page){
        Panel top=new Panel{Dock=DockStyle.Top,Height=118,BackColor=Color.FromArgb(22,24,29)};
        Label title=new Label{Text="世界地图",Dock=DockStyle.Top,Height=26,Font=new Font(Font.FontFamily,12,FontStyle.Bold),ForeColor=Color.White};
        Label sub=new Label{Text="资源点 + 兴趣点 + 生物群系 · 玩家坐标实时定位 · 拖动平移 / 滚轮缩放 / 双击居中",Dock=DockStyle.Top,Height=20,ForeColor=Color.FromArgb(137,167,182)};
        FlowLayoutPanel actions=new FlowLayoutPanel{Dock=DockStyle.Top,Height=36,FlowDirection=FlowDirection.LeftToRight,WrapContents=false,Padding=new Padding(0,3,0,0)};
        Button fit=Button("适应世界",delegate{map.FitWorld();});fit.Width=86;actions.Controls.Add(fit);
        Button center=Button("居中玩家",delegate{map.CenterPlayer();});center.Width=86;actions.Controls.Add(center);
        Button zin=Button("+",delegate{map.ZoomIn();});zin.Width=30;actions.Controls.Add(zin);
        Button zout=Button("-",delegate{map.ZoomOut();});zout.Width=30;actions.Controls.Add(zout);
        Button import=Button("导入地图配置",delegate{ImportSn2Map();});import.Width=108;actions.Controls.Add(import);
        FlowLayoutPanel layers=new FlowLayoutPanel{Dock=DockStyle.Top,Height=30,FlowDirection=FlowDirection.LeftToRight,WrapContents=false,Padding=new Padding(0,2,0,0)};
        CheckBox seeded=new CheckBox{Text="世界种子点",Checked=true,AutoSize=true,Margin=new Padding(2,4,16,3),ForeColor=ForeColor};
        seeded.CheckedChanged+=delegate{map.ShowSeeded=seeded.Checked;};
        CheckBox loaded=new CheckBox{Text="已加载物资",Checked=true,AutoSize=true,Margin=new Padding(0,4,16,3),ForeColor=ForeColor};
        loaded.CheckedChanged+=delegate{map.ShowLoaded=loaded.Checked;};
        CheckBox pois=new CheckBox{Text="兴趣点",Checked=true,AutoSize=true,Margin=new Padding(0,4,16,3),ForeColor=ForeColor};
        pois.CheckedChanged+=delegate{map.ShowPois=pois.Checked;};
        CheckBox regions=new CheckBox{Text="生物群系",Checked=true,AutoSize=true,Margin=new Padding(0,4,0,3),ForeColor=ForeColor};
        regions.CheckedChanged+=delegate{map.ShowRegions=regions.Checked;};
        layers.Controls.Add(seeded);layers.Controls.Add(loaded);layers.Controls.Add(pois);layers.Controls.Add(regions);
        CheckBox showMates=new CheckBox{Text="队友",Checked=true,AutoSize=true,Margin=new Padding(0,4,16,3),ForeColor=ForeColor};
        showMates.CheckedChanged+=delegate{map.ShowTeammates=showMates.Checked;};
        layers.Controls.Add(showMates);
        top.Controls.Add(layers);top.Controls.Add(actions);top.Controls.Add(sub);top.Controls.Add(title);
        map.Dock=DockStyle.Fill;map.Margin=new Padding(0);
        Label hint=new Label{Dock=DockStyle.Bottom,Height=24,Text="地图坐标单位为米；圆点=物资，菱形=兴趣点；悬停查看名称与距离；点击底部 POI 图例可开关分类。F8 随时打开地图。",ForeColor=Color.FromArgb(129,151,166)};
        page.Controls.Add(map);page.Controls.Add(hint);page.Controls.Add(top);
    }
    void ImportSn2Map(){
        using(OpenFileDialog dialog=new OpenFileDialog()) {
            dialog.Filter="sn2map 用户配置 (*.json)|*.json|所有文件 (*.*)|*.*";
            dialog.Title="导入 sn2map 用户配置";
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            try {
                int applied=ApplySn2MapConfig(dialog.FileName);
                string[] hidden=map.HiddenPoiCategories;
                MessageBox.Show(this,"已应用 "+applied+" 个分类显隐设置，当前隐藏 "+hidden.Length+" 个分类。\n点击地图底部 POI 图例可单独开关。","地图配置",MessageBoxButtons.OK,MessageBoxIcon.Information);
            } catch(Exception e) {
                Files.Log("sn2map import: "+e);
                MessageBox.Show(this,"导入失败："+e.Message,"地图配置",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }
    }
    internal int ApplySn2MapConfig(string path){
        int applied=map.ApplySn2MapConfig(path);
        Files.WriteJson("evidence/sn2map-import.json",new{file=Path.GetFileName(path),applied=applied,hidden=map.HiddenPoiCategories});
        return applied;
    }
    void BuildMemory(Panel page){
        FlowLayoutPanel body=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true};
        body.Controls.Add(new Label{Text="内存功能",Font=new Font(Font.FontFamily,13,FontStyle.Bold),AutoSize=true,Margin=new Padding(0,4,0,7),ForeColor=Color.White});
        body.Controls.Add(new Label{Text="运行时写入游戏内存，不修改存档。容量同时写入 UWEInventoryComponent.MaxItems 与背包存储容器上限；应用后关闭并重新打开背包即可看到新增格子。",Width=650,Height=38,ForeColor=Color.FromArgb(154,183,196)});
        FlowLayoutPanel row=Row("背包容量（格）");
        backpackCapacity.Minimum=5;backpackCapacity.Maximum=500;backpackCapacity.Increment=5;backpackCapacity.Width=110;backpackCapacity.Height=29;
        backpackCapacity.BackColor=Color.FromArgb(25,43,55);backpackCapacity.ForeColor=ForeColor;backpackCapacity.Value=current.BackpackCapacity>0?Math.Max(5,Math.Min(500,current.BackpackCapacity)):23;
        row.Controls.Add(backpackCapacity);body.Controls.Add(row);
        backpackEnabled.Text="启用自定义背包容量（关闭后恢复游戏原始容量）";backpackEnabled.AutoSize=true;backpackEnabled.ForeColor=ForeColor;backpackEnabled.Margin=new Padding(0,6,0,8);
        backpackEnabled.CheckedChanged+=delegate{if(loading)return;if(backpackEnabled.Checked)ApplyBackpackCapacity((int)backpackCapacity.Value);else DisableBackpackCapacity();};
        body.Controls.Add(backpackEnabled);
        FlowLayoutPanel actions=new FlowLayoutPanel{Width=650,Height=42,FlowDirection=FlowDirection.LeftToRight,WrapContents=false,Margin=new Padding(0,2,0,4)};
        Button apply=Button("应用容量",delegate{ApplyBackpackCapacity((int)backpackCapacity.Value);});apply.Width=106;actions.Controls.Add(apply);
        Button read=Button("读取当前",delegate{Frame f=engine.Latest;backpackPending=0;int live=Math.Max(f.BackpackCapacity,f.BackpackContainerCapacity);if(live>0)backpackCapacity.Value=Math.Max(5,Math.Min(500,live));backpackStatus.Text="当前容量 "+(live>0?live+" 格":"读取中")+(string.IsNullOrEmpty(f.BackpackStatus)?"":" · "+f.BackpackStatus);});read.Width=96;actions.Controls.Add(read);
        foreach(int preset in new[]{50,100,200}) {
            int value=preset;Button quick=Button(value.ToString()+" 格",delegate{backpackCapacity.Value=value;ApplyBackpackCapacity(value);});quick.Width=76;actions.Controls.Add(quick);
        }
        body.Controls.Add(actions);
        backpackStatus.Width=650;backpackStatus.Height=48;backpackStatus.ForeColor=Color.FromArgb(146,196,211);backpackStatus.Text="当前容量：读取中…";
        body.Controls.Add(backpackStatus);
        body.Controls.Add(new Label{Text="说明：初始背包 23 格，游戏内升级后会更大；输入框显示当前实际容量。打开开关后写入自定义容量并保持；关闭开关立即恢复游戏原始容量。设置过大时背包窗口可能超出屏幕。",Width=650,Height=52,ForeColor=Color.FromArgb(129,151,166),Margin=new Padding(0,8,0,0)});
        body.Controls.Add(new Label{Text="玩家属性",Font=new Font(Font.FontFamily,12,FontStyle.Bold),AutoSize=true,Margin=new Padding(0,18,0,4),ForeColor=Color.White});
        body.Controls.Add(new Label{Text="运行时锁定玩家属性，不修改存档。无敌会清零全部伤害倍率并把生命钉在上限；无消耗饱食度/饥渴会把食物与水分保持满值；无消耗氧气把氧气钉在上限，不窒息保持氧气不低于 1；工具无限电量会轮询全部存活电池与工具并顶满。",Width=650,Height=52,ForeColor=Color.FromArgb(154,183,196)});
        FlowLayoutPanel attrRow1=new FlowLayoutPanel{Width=650,Height=36,FlowDirection=FlowDirection.LeftToRight,WrapContents=false,Margin=new Padding(0,2,0,0)};
        FlowLayoutPanel attrRow2=new FlowLayoutPanel{Width=650,Height=36,FlowDirection=FlowDirection.LeftToRight,WrapContents=false,Margin=new Padding(0,0,0,0)};
        AttributeCheck(godMode,"无敌","Zeroes every DamageMultiplier and pins Health to MaxHealth.");
        AttributeCheck(noFoodDrain,"无消耗饱食度","StarvationRateScalar = 0");
        AttributeCheck(noWaterDrain,"无消耗饥渴","DehydrationRateScalar = 0");
        AttributeCheck(noOxygenDrain,"无消耗氧气","Pins Oxygen current to MaxOxygen");
        AttributeCheck(noSuffocation,"不窒息","SuffocationRateScalar = 0");
        AttributeCheck(infiniteBattery,"工具无限电量","Tops EnergyLevel of live batteries / tools");
        attrRow1.Controls.Add(godMode);attrRow1.Controls.Add(noFoodDrain);attrRow1.Controls.Add(noWaterDrain);
        attrRow2.Controls.Add(noOxygenDrain);attrRow2.Controls.Add(noSuffocation);attrRow2.Controls.Add(infiniteBattery);
        body.Controls.Add(attrRow1);body.Controls.Add(attrRow2);
        attributeStatus.Width=650;attributeStatus.Height=48;attributeStatus.ForeColor=Color.FromArgb(146,196,211);
        attributeStatus.Text="玩家属性：等待游戏连接…";
        body.Controls.Add(attributeStatus);
        body.Controls.Add(new Label{Text="说明：开关立即写入当前进程，关闭开关时会恢复对应速率标量 1.0 与伤害倍率 1.0。生命 / 氧气 / 食物 / 水分每 100ms 刷新。",Width=650,Height=38,ForeColor=Color.FromArgb(129,151,166),Margin=new Padding(0,8,0,0)});
        BuildMovement(body);
        BuildLongArm(body);
        body.Controls.Add(new Label{Text="合成与资源拾取",Font=new Font(Font.FontFamily,12,FontStyle.Bold),AutoSize=true,Margin=new Padding(0,18,0,4),ForeColor=Color.White});
        noCraftMaterials.Text="无需物资合成";noCraftMaterials.AutoSize=true;noCraftMaterials.Margin=new Padding(0,9,0,5);
        noCraftMaterials.CheckedChanged+=delegate{if(!loading)ApplyEconomy();};body.Controls.Add(noCraftMaterials);
        body.Controls.Add(new Label{Text="使用游戏自身的免材料开关，不自动解锁蓝图。切换后关闭并重新打开合成界面，以刷新材料提示。",Width=640,Height=38,ForeColor=Color.FromArgb(154,183,196)});
        craftStatus.Width=640;craftStatus.Height=30;craftStatus.ForeColor=Color.FromArgb(146,196,211);body.Controls.Add(craftStatus);
        pickupMultiplierEnabled.Text="启用资源拾取倍率";pickupMultiplierEnabled.AutoSize=true;pickupMultiplierEnabled.Margin=new Padding(0,10,0,5);
        pickupMultiplierEnabled.CheckedChanged+=delegate{if(!loading)ApplyEconomy();};body.Controls.Add(pickupMultiplierEnabled);
        FlowLayoutPanel pickupRow=Row("拾取倍率（1–100）");pickupMultiplier.Minimum=1;pickupMultiplier.Maximum=100;pickupMultiplier.Value=1;pickupMultiplier.Width=90;
        pickupMultiplier.BackColor=Color.FromArgb(25,43,55);pickupMultiplier.ForeColor=ForeColor;pickupMultiplier.ValueChanged+=delegate{if(!loading)ApplyEconomy();};pickupRow.Controls.Add(pickupMultiplier);
        foreach(int value in new[]{1,2,5,10}){int n=value;Button quick=Button(n+" 倍",delegate{pickupMultiplier.Value=n;});quick.Width=65;pickupRow.Controls.Add(quick);}body.Controls.Add(pickupRow);
        body.Controls.Add(new Label{Text="仅增加本机玩家拾取的矿物、植物及材料数量，不循环放大已有背包、不放大合成产物。工具、装备和唯一物品不参与。1 倍或关闭开关即恢复原版拾取。",Width=640,Height=55,ForeColor=Color.FromArgb(154,183,196)});
        pickupStatus.Width=640;pickupStatus.Height=48;pickupStatus.ForeColor=Color.FromArgb(146,196,211);body.Controls.Add(pickupStatus);
        body.Controls.Add(new Label{Text="获得的物品会随游戏正常保存；关闭功能不会删除已经获得的物品。背包空间不足时仍由游戏决定是否允许拾取。",Width=640,Height=38,ForeColor=Color.FromArgb(129,151,166)});
        page.Controls.Add(body);
    }
    void ApplyEconomy(){
        current.NoCraftMaterials=noCraftMaterials.Checked;current.PickupMultiplierEnabled=pickupMultiplierEnabled.Checked;current.PickupMultiplier=(int)pickupMultiplier.Value;Save();
        craftStatus.Text="设置已保存，等待应用…";pickupStatus.Text="设置已保存，等待应用…";
    }
    internal void SetEconomy(bool freeCraft,bool multiply,int value){loading=true;noCraftMaterials.Checked=freeCraft;pickupMultiplierEnabled.Checked=multiply;pickupMultiplier.Value=Math.Max(1,Math.Min(100,value));loading=false;ApplyEconomy();}
    void BuildMovement(FlowLayoutPanel body){
        body.Controls.Add(new Label{Text="移动与冲刺",Font=new Font(Font.FontFamily,12,FontStyle.Bold),AutoSize=true,Margin=new Padding(0,18,0,4),ForeColor=Color.White});
        customMoveSpeed.Text="启用自定义移动速度";customMoveSpeed.AutoSize=true;customMoveSpeed.Margin=new Padding(0,9,0,5);
        customMoveSpeed.CheckedChanged+=delegate{if(!loading)ApplyMovement();};body.Controls.Add(customMoveSpeed);
        FlowLayoutPanel speedRow=Row("移动速度倍率");moveSpeed.Minimum=0.10m;moveSpeed.Maximum=10m;moveSpeed.DecimalPlaces=2;moveSpeed.Increment=0.10m;moveSpeed.Value=1m;moveSpeed.Width=95;
        moveSpeed.BackColor=Color.FromArgb(25,43,55);moveSpeed.ForeColor=ForeColor;moveSpeed.ValueChanged+=delegate{if(!loading)ApplyMovement();};speedRow.Controls.Add(moveSpeed);
        foreach(int percent in new[]{100,150,200,300}){int n=percent;Button quick=Button((n/100m).ToString("0.##")+" 倍",delegate{moveSpeed.Value=n/100m;});quick.Width=72;speedRow.Controls.Add(quick);}body.Controls.Add(speedRow);
        body.Controls.Add(new Label{Text="1.00 倍为原有速度，可设置 0.10–10.00 倍。只调整当前玩家，关闭后恢复启用前的速度。",Width=640,Height=38,ForeColor=Color.FromArgb(154,183,196)});
        customDashDistance.Text="启用自定义冲刺距离";customDashDistance.AutoSize=true;customDashDistance.Margin=new Padding(0,9,0,5);
        customDashDistance.CheckedChanged+=delegate{if(!loading)ApplyMovement();};body.Controls.Add(customDashDistance);
        FlowLayoutPanel dashRow=Row("冲刺距离（米）");dashDistance.Minimum=1;dashDistance.Maximum=100;dashDistance.Increment=1;dashDistance.Value=10;dashDistance.Width=95;
        dashDistance.BackColor=Color.FromArgb(25,43,55);dashDistance.ForeColor=ForeColor;dashDistance.ValueChanged+=delegate{if(!loading)ApplyMovement();};dashRow.Controls.Add(dashDistance);
        foreach(int meters in new[]{5,10,20,50}){int n=meters;Button quick=Button(n+" 米",delegate{dashDistance.Value=n;});quick.Width=72;dashRow.Controls.Add(quick);}body.Controls.Add(dashRow);
        body.Controls.Add(new Label{Text="设置单次冲刺的目标距离，范围 1–100 米。实际位移受地形和碰撞影响；关闭后恢复启用前的参数。",Width=640,Height=38,ForeColor=Color.FromArgb(154,183,196)});
        dashNoCooldown.Text="冲刺无冷却";dashNoCooldown.AutoSize=true;dashNoCooldown.Margin=new Padding(0,9,0,3);
        dashNoCooldown.CheckedChanged+=delegate{if(!loading)ApplyMovement();};body.Controls.Add(dashNoCooldown);
        body.Controls.Add(new Label{Text="清空冲刺能力的冷却效果绑定，可连续冲刺；关闭或正常退出时恢复原冷却效果。不修改冷却时长数值本身。",Width=640,Height=38,ForeColor=Color.FromArgb(154,183,196)});
        Button reset=Button("关闭并恢复移动 / 冲刺",delegate{SetMovement(false,100,false,10,false);});reset.Width=210;body.Controls.Add(reset);
        movementStatus.Width=640;movementStatus.Height=48;movementStatus.ForeColor=Color.FromArgb(146,196,211);movementStatus.Text="移动与冲刺：等待游戏连接…";body.Controls.Add(movementStatus);
    }
    void ApplyMovement(){
        current.CustomMoveSpeedEnabled=customMoveSpeed.Checked;current.MoveSpeedPercent=(int)(moveSpeed.Value*100m);
        current.CustomDashDistanceEnabled=customDashDistance.Checked;current.DashDistanceMeters=(int)dashDistance.Value;
        current.CustomDashNoCooldown=dashNoCooldown.Checked;
        Save();movementStatus.Text="设置已保存，等待应用…";
    }
    internal void SetMovement(bool speedEnabled,int speedPercent,bool dashEnabled,int meters,bool noCooldown=false){
        loading=true;customMoveSpeed.Checked=speedEnabled;moveSpeed.Value=Math.Max(10,Math.Min(1000,speedPercent))/100m;
        customDashDistance.Checked=dashEnabled;dashDistance.Value=Math.Max(1,Math.Min(100,meters));dashNoCooldown.Checked=noCooldown;loading=false;ApplyMovement();
    }
    void BuildLongArm(FlowLayoutPanel body){
        body.Controls.Add(new Label{Text="长臂猿（无视距离交互 / 拾取）",Font=new Font(Font.FontFamily,12,FontStyle.Bold),AutoSize=true,Margin=new Padding(0,18,0,4),ForeColor=Color.White});
        longArm.Text="启用长臂猿";longArm.AutoSize=true;longArm.Margin=new Padding(0,9,0,5);
        longArm.CheckedChanged+=delegate{if(!loading)ApplyLongArm();};body.Controls.Add(longArm);
        FlowLayoutPanel reachRow=Row("交互与拾取距离（米）");longArmMeters.Minimum=2;longArmMeters.Maximum=2000;longArmMeters.Increment=10;longArmMeters.Value=50;longArmMeters.Width=95;
        longArmMeters.BackColor=Color.FromArgb(25,43,55);longArmMeters.ForeColor=ForeColor;longArmMeters.ValueChanged+=delegate{if(!loading)ApplyLongArm();};reachRow.Controls.Add(longArmMeters);
        foreach(int meters in new[]{10,50,200,500}){int n=meters;Button quick=Button(n+" 米",delegate{longArmMeters.Value=n;});quick.Width=72;reachRow.Controls.Add(quick);}body.Controls.Add(reachRow);
        body.Controls.Add(new Label{Text="把本机玩家的交互 / 拾取判定距离改为设定值，准星对着远处目标即可互动或拾取。范围 2–2000 米；关闭开关或退出 ESP 时恢复原版距离。",Width=640,Height=55,ForeColor=Color.FromArgb(154,183,196)});
        Button resetLongArm=Button("关闭长臂猿并恢复",delegate{SetLongArm(false,50);});resetLongArm.Width=190;body.Controls.Add(resetLongArm);
        longArmStatus.Width=640;longArmStatus.Height=40;longArmStatus.ForeColor=Color.FromArgb(146,196,211);longArmStatus.Text="长臂猿：等待游戏连接…";body.Controls.Add(longArmStatus);
    }
    void ApplyLongArm(){
        current.LongArmEnabled=longArm.Checked;current.LongArmMeters=(int)longArmMeters.Value;
        Save();longArmStatus.Text="设置已保存，等待应用…";
    }
    internal void SetLongArm(bool enabled,int meters){
        loading=true;longArm.Checked=enabled;longArmMeters.Value=Math.Max(2,Math.Min(2000,meters));loading=false;ApplyLongArm();
    }
    sealed class FishItem {
        internal string Cls,Label;
        internal FishItem(string cls,string label){Cls=cls;Label=label;}
        public override string ToString(){return Label+"  ·  "+Cls;}
    }
    void BuildPickupPage(Panel page){
        FlowLayoutPanel body=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,BackColor=Color.FromArgb(22,24,29),Padding=new Padding(22,14,22,10)};
        page.Controls.Add(body);
        body.Controls.Add(new Label{Text="自动拾取列表",Font=new Font(Font.FontFamily,14,FontStyle.Bold),AutoSize=true,Margin=new Padding(0,2,0,2),ForeColor=Color.White});
        body.Controls.Add(new Label{Text="勾选需要自动拾取的鱼类。脚本在游戏线程扫描范围内最近的一条并调用背包原生拾取，不转视角、不按键。",Width=700,Height=38,ForeColor=Color.FromArgb(154,183,196)});
        autoPickup.Text="启用自动拾鱼";autoPickup.AutoSize=true;autoPickup.Margin=new Padding(0,9,0,5);
        autoPickup.CheckedChanged+=delegate{if(!loading)ApplyAutoPickup();};body.Controls.Add(autoPickup);
        FlowLayoutPanel rangeRow=Row("自动拾取范围（米）");autoPickupMeters.Minimum=3;autoPickupMeters.Maximum=300;autoPickupMeters.Increment=5;autoPickupMeters.Value=30;autoPickupMeters.Width=95;
        autoPickupMeters.BackColor=Color.FromArgb(25,43,55);autoPickupMeters.ForeColor=ForeColor;autoPickupMeters.ValueChanged+=delegate{if(!loading)ApplyAutoPickup();};rangeRow.Controls.Add(autoPickupMeters);
        foreach(int meters in new[]{10,30,50,100}){int n=meters;Button quick=Button(n+" 米",delegate{autoPickupMeters.Value=n;});quick.Width=72;rangeRow.Controls.Add(quick);}body.Controls.Add(rangeRow);
        Button resetAuto=Button("关闭自动拾鱼",delegate{SetAutoPickup(false,30,"E");});resetAuto.Width=170;body.Controls.Add(resetAuto);
        autoPickupStatus.Width=700;autoPickupStatus.Height=40;autoPickupStatus.ForeColor=Color.FromArgb(146,196,211);autoPickupStatus.Text="自动拾取：等待游戏连接…";body.Controls.Add(autoPickupStatus);
        body.Controls.Add(new Label{Text="可拾取鱼类（勾选生效）",Font=new Font(Font.FontFamily,10,FontStyle.Bold),AutoSize=true,Margin=new Padding(0,12,0,3),ForeColor=Color.White});
        autoPickupList.Width=700;autoPickupList.Height=300;autoPickupList.CheckOnClick=true;autoPickupList.IntegralHeight=false;
        autoPickupList.BackColor=Color.FromArgb(20,35,46);autoPickupList.ForeColor=ForeColor;autoPickupList.BorderStyle=BorderStyle.None;
        loading=true;
        foreach(string cls in AutoPickupCatalog.Classes){
            FishItem item=new FishItem(cls,AutoPickupCatalog.Label(cls));
            autoPickupList.Items.Add(item,current.AutoPickupClasses.Contains(cls));
        }
        loading=false;
        autoPickupList.ItemCheck+=delegate{if(loading||!IsHandleCreated)return;BeginInvoke((Action)ApplyAutoPickup);};
        body.Controls.Add(autoPickupList);
        body.Controls.Add(new Label{Text="列表变更会即时写入 autofish.cfg；游戏内脚本每 0.4 秒读取一次。首次运行需要在游戏里按一次 Ctrl+R 或重启游戏加载脚本。",Width=700,Height=38,ForeColor=Color.FromArgb(129,151,166)});
    }
    void ApplyAutoPickup(){
        current.AutoPickupEnabled=autoPickup.Checked;current.AutoPickupMeters=(int)autoPickupMeters.Value;
        List<string> classes=new List<string>();
        foreach(object item in autoPickupList.CheckedItems){FishItem fish=item as FishItem;if(fish!=null)classes.Add(fish.Cls);}
        current.AutoPickupClasses=classes;
        Save();AutoPickupFeatures.WriteConfig(current);autoPickupStatus.Text="设置已保存，等待应用…";
    }
    internal void SetAutoPickup(bool enabled,int meters,string key){
        loading=true;autoPickup.Checked=enabled;autoPickupMeters.Value=Math.Max(3,Math.Min(300,meters));
        current.AutoPickupKey=(key=="F"||key=="左键"||key=="右键")?key:"E";loading=false;ApplyAutoPickup();
    }
    void VisualCheck(FlowLayoutPanel body,CheckBox box,string text,string description){
        box.Text=text;box.AutoSize=true;box.Font=new Font(Font.FontFamily,10,FontStyle.Bold);box.Margin=new Padding(0,10,0,3);
        box.CheckedChanged+=delegate{if(!loading)ApplyVisual();};body.Controls.Add(box);
        body.Controls.Add(new Label{Text=description,Width=620,Height=25,ForeColor=Color.FromArgb(147,169,186),Margin=new Padding(22,0,0,1)});
    }
    void VisualNumber(FlowLayoutPanel body,NumericUpDown number,string text,decimal min,decimal max,decimal step){
        FlowLayoutPanel row=Row(text);number.Minimum=min;number.Maximum=max;number.Increment=step;number.DecimalPlaces=2;number.Width=110;
        number.BackColor=Color.FromArgb(25,43,55);number.ForeColor=ForeColor;
        number.ValueChanged+=delegate{if(!loading)ApplyVisual();};row.Controls.Add(number);body.Controls.Add(row);
    }
    void BuildVisual(Panel page){
        FlowLayoutPanel body=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true};
        body.Controls.Add(new Label{Text="视觉增强",Font=new Font(Font.FontFamily,13,FontStyle.Bold),AutoSize=true,Margin=new Padding(0,4,0,7)});
        body.Controls.Add(new Label{Text="海底、洞穴和昏暗区域的画面辅助。与物资 ESP 独立；开关即时生效，关闭或正常退出时恢复原参数。",Width=630,Height=38,ForeColor=Color.FromArgb(154,183,196)});
        FlowLayoutPanel actions=new FlowLayoutPanel{Width=640,Height=40,WrapContents=false};
        Button preset=Button("深海清晰预设",delegate{SetVisualPreset(true);});preset.Width=145;actions.Controls.Add(preset);
        Button reset=Button("全部关闭 / 恢复",delegate{SetVisualPreset(false);});reset.Width=155;actions.Controls.Add(reset);body.Controls.Add(actions);
        VisualCheck(body,visualBrighten,"暗部提亮","提高显示 Gamma，增强阴影细节；建议 2.80–3.40，过高会使画面发灰。");
        VisualNumber(body,visualGamma,"显示 Gamma",2.20m,4.40m,0.10m);
        VisualCheck(body,visualExposure,"深海曝光补偿","提高环境曝光；洞穴里可逐步增加，亮区建议降低以免过曝。");
        VisualNumber(body,visualExposureBias,"曝光补偿（EV）",0m,3m,0.25m);
        VisualCheck(body,visualClearWater,"水下清晰","减弱水下 / 生物群系后处理材质滤镜；保留几何、资源和水面，不移除实体遮挡。");
        VisualCheck(body,visualNoVignette,"去除暗角","减轻屏幕边缘发黑，方便观察周围环境。");
        VisualCheck(body,visualNoMotionBlur,"关闭运动模糊","转动视角时保留更多细节。");
        VisualCheck(body,visualLowBloom,"减少泛光","减轻发光植物和强光周围的光晕。");
        visualStatus.Width=630;visualStatus.Height=46;visualStatus.ForeColor=Color.FromArgb(119,200,224);visualStatus.Margin=new Padding(0,16,0,8);body.Controls.Add(visualStatus);
        page.Controls.Add(body);
    }
    void SetVisualPreset(bool enabled){
        loading=true;visualBrighten.Checked=enabled;visualExposure.Checked=enabled;visualClearWater.Checked=enabled;
        visualNoVignette.Checked=enabled;visualNoMotionBlur.Checked=enabled;visualLowBloom.Checked=enabled;
        if(enabled){visualGamma.Value=3.00m;visualExposureBias.Value=1.50m;}
        loading=false;ApplyVisual();
    }
    void ApplyVisual(){
        current.VisualBrighten=visualBrighten.Checked;current.VisualExposure=visualExposure.Checked;current.VisualClearWater=visualClearWater.Checked;
        current.VisualNoVignette=visualNoVignette.Checked;current.VisualNoMotionBlur=visualNoMotionBlur.Checked;current.VisualLowBloom=visualLowBloom.Checked;
        current.VisualGamma=(int)(visualGamma.Value*100);current.VisualExposureBias=(int)(visualExposureBias.Value*100);Save();visualStatus.Text="已保存视觉设置，等待应用…";
    }
    void AttributeCheck(CheckBox box,string text,string tip) {
        box.Text=text;box.AutoSize=true;box.Margin=new Padding(0,8,26,3);box.ForeColor=ForeColor;box.AccessibleDescription=tip;
        box.CheckedChanged+=delegate{if(!loading)ApplyAttributes();};
    }
    void ApplyAttributes() {
        current.GodMode=godMode.Checked;current.NoFoodDrain=noFoodDrain.Checked;
        current.NoWaterDrain=noWaterDrain.Checked;current.NoOxygenDrain=noOxygenDrain.Checked;
        current.NoSuffocation=noSuffocation.Checked;current.InfiniteBattery=infiniteBattery.Checked;
        Save();
        attributeStatus.Text="已保存属性开关，等待游戏线程写入…";
    }
    void ApplyBackpackCapacity(int value){
        current.BackpackCapacity=value;current.BackpackEnabled=true;
        if(!backpackEnabled.Checked){loading=true;backpackEnabled.Checked=true;loading=false;}
        Save();
        backpackPending=value;backpackPendingUntil=DateTime.UtcNow.AddSeconds(5);
        engine.RequestBackpackCapacity(value);
        backpackStatus.Text="已启用 · 正在写入 "+value+" 格…";
    }
    void DisableBackpackCapacity(){
        current.BackpackEnabled=false;
        backpackPending=0;
        Save();
        engine.RequestBackpackRestore();
        backpackStatus.Text="已关闭 · 正在恢复游戏原始容量…";
    }
    void LoadSettings(){
        loading=true;enabled.Checked=current.Enabled;shape.SelectedItem=current.Shape;
        numbers["distance"].Value=current.MaxDistance;numbers["size"].Value=current.MarkerSize;numbers["font"].Value=current.FontSize;numbers["opacity"].Value=current.Opacity;numbers["max"].Value=current.MaxMarkers;numbers["refresh"].Value=current.RefreshMs;
        checks["labels"].Checked=current.Labels;checks["distances"].Checked=current.Distances;checks["overlap"].Checked=current.AvoidOverlap;checks["status"].Checked=current.ShowStatus;
        foreach(string c in Catalog.Groups)checks[c].Checked=current.CategoryEnabled(c);
        backpackCapacity.Value=current.BackpackCapacity>0?Math.Max(5,Math.Min(500,current.BackpackCapacity)):23;
        backpackEnabled.Checked=current.BackpackEnabled;
        backpackPending=current.BackpackEnabled&&current.BackpackCapacity>=5?current.BackpackCapacity:0;
        backpackPendingUntil=DateTime.UtcNow.AddSeconds(10);
        godMode.Checked=current.GodMode;noFoodDrain.Checked=current.NoFoodDrain;
        noWaterDrain.Checked=current.NoWaterDrain;noOxygenDrain.Checked=current.NoOxygenDrain;
        noSuffocation.Checked=current.NoSuffocation;infiniteBattery.Checked=current.InfiniteBattery;
        visualBrighten.Checked=current.VisualBrighten;visualExposure.Checked=current.VisualExposure;visualClearWater.Checked=current.VisualClearWater;
        visualNoVignette.Checked=current.VisualNoVignette;visualNoMotionBlur.Checked=current.VisualNoMotionBlur;visualLowBloom.Checked=current.VisualLowBloom;
        visualGamma.Value=current.VisualGamma/100m;visualExposureBias.Value=current.VisualExposureBias/100m;
        longArm.Checked=current.LongArmEnabled;longArmMeters.Value=Math.Max(2,Math.Min(2000,current.LongArmMeters));
        autoPickup.Checked=current.AutoPickupEnabled;autoPickupMeters.Value=Math.Max(3,Math.Min(300,current.AutoPickupMeters));
        autoPickupKey.SelectedItem=current.AutoPickupKey;
        noCraftMaterials.Checked=current.NoCraftMaterials;pickupMultiplierEnabled.Checked=current.PickupMultiplierEnabled;pickupMultiplier.Value=current.PickupMultiplier;
        customMoveSpeed.Checked=current.CustomMoveSpeedEnabled;moveSpeed.Value=Math.Max(10,Math.Min(1000,current.MoveSpeedPercent))/100m;
        customDashDistance.Checked=current.CustomDashDistanceEnabled;dashDistance.Value=Math.Max(1,Math.Min(100,current.DashDistanceMeters));
        dashNoCooldown.Checked=current.CustomDashNoCooldown;
        preview.Shape=current.Shape;preview.MarkerSize=current.MarkerSize;preview.Invalidate();
        rules.Rows.Clear();foreach(Rule r in current.Rules)rules.Rows.Add(r.Enabled,r.Keyword,r.Label,r.Shape,r.Color,r.Distance,r.Icon);
        loading=false;
    }
    void CommitGeneral(){
        current.Enabled=enabled.Checked;current.Shape=shape.SelectedItem as string??"菱形";
        current.MaxDistance=(int)numbers["distance"].Value;current.MarkerSize=(int)numbers["size"].Value;current.FontSize=(int)numbers["font"].Value;current.Opacity=(int)numbers["opacity"].Value;current.MaxMarkers=(int)numbers["max"].Value;current.RefreshMs=(int)numbers["refresh"].Value;
        current.Labels=checks["labels"].Checked;current.Distances=checks["distances"].Checked;current.AvoidOverlap=checks["overlap"].Checked;current.ShowStatus=checks["status"].Checked;
        current.Ores=checks["ore"].Checked;current.Plants=checks["plant"].Checked;current.Tech=checks["tech"].Checked;current.Organic=checks["organic"].Checked;current.Other=checks["other"].Checked;
        preview.Shape=current.Shape;preview.MarkerSize=current.MarkerSize;preview.Invalidate();Save();RefreshResources(true);
    }
    void Save(){
        if(verifyingVisualUi){current.Clamp();return;}
        current.Clamp();try{Files.WriteJson("settings.json",current);if(Applied!=null)Applied(current.Clone());}catch(Exception e){status.Text="保存失败："+e.Message;Files.Log(e.ToString());}
    }
    internal void ToggleEnabled(){enabled.Checked=!enabled.Checked;}
    void BuildResources(Panel page){
        Panel top=new Panel{Dock=DockStyle.Top,Height=86};
        Label hint=new Label{Text="分类总开关 → 类型开关 → 单个物品。上级关闭会隐藏全部下级。\n目录覆盖整个世界；数量为当前区域实时数量，未进入区域显示“未加载”。",Dock=DockStyle.Top,Height=48};top.Controls.Add(hint);
        search.Dock=DockStyle.Bottom;search.Height=28;search.BackColor=Color.FromArgb(27,45,57);search.ForeColor=ForeColor;search.TextChanged+=delegate{RefreshResources(true);};top.Controls.Add(search);
        resources.Dock=DockStyle.Fill;resources.CheckBoxes=true;resources.HideSelection=false;resources.FullRowSelect=true;resources.ShowNodeToolTips=true;resources.ItemHeight=29;resources.BackColor=Color.FromArgb(20,35,46);resources.ForeColor=ForeColor;resources.BorderStyle=BorderStyle.None;
        resources.AfterCheck+=delegate(object sender,TreeViewEventArgs e){
            if(populating||e.Node.Tag==null)return;ApplyNode(e.Node.Tag.ToString(),e.Node.Checked);Save();SyncCategoryChecks();RefreshResources(true);
        };
        resources.NodeMouseDoubleClick+=delegate(object sender,TreeNodeMouseClickEventArgs e){if(e.Node.Tag!=null&&e.Node.Tag.ToString().StartsWith("item:")){string cls=e.Node.Tag.ToString().Substring(5);AddRule(cls,Catalog.ItemLabel(cls));}};
        FlowLayoutPanel actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=80,Padding=new Padding(0,6,0,0)};
        Button all=Button("全选搜索物品",delegate{SetVisibleChecks(true);});all.Width=130;actions.Controls.Add(all);
        Button none=Button("取消搜索物品",delegate{SetVisibleChecks(false);});none.Width=130;actions.Controls.Add(none);
        Button expand=Button("展开全部",delegate{resources.ExpandAll();});expand.Width=110;actions.Controls.Add(expand);
        Button collapse=Button("折叠全部",delegate{resources.CollapseAll();});collapse.Width=110;actions.Controls.Add(collapse);
        selectionInfo.Width=650;selectionInfo.Height=25;selectionInfo.ForeColor=Color.FromArgb(146,171,186);actions.Controls.Add(selectionInfo);
        foreach(string cls in current.KnownResourceClasses)knownClasses[cls]=Catalog.Label(cls);
        page.Controls.Add(resources);page.Controls.Add(actions);page.Controls.Add(top);
    }
    void SyncCategoryChecks(){bool was=loading;loading=true;foreach(string c in Catalog.Groups)checks[c].Checked=current.CategoryEnabled(c);loading=was;}
    void ApplyNode(string key,bool value){
        if(key.StartsWith("cat:")){current.SetCategory(key.Substring(4),value);return;}
        List<string> hidden=key.StartsWith("form:")?current.HiddenForms:current.HiddenClasses;string id=key.Substring(5);
        hidden.RemoveAll(c=>string.Equals(c,id,StringComparison.OrdinalIgnoreCase));if(!value)hidden.Add(id);
    }
    IEnumerable<TreeNode> Nodes(TreeNodeCollection source){foreach(TreeNode node in source){yield return node;foreach(TreeNode child in Nodes(node.Nodes))yield return child;}}
    void SetVisibleChecks(bool value){
        foreach(TreeNode node in Nodes(resources.Nodes).ToArray())if(node.Tag!=null&&node.Tag.ToString().StartsWith("item:"))ApplyNode(node.Tag.ToString(),value);
        Save();RefreshResources(true);
    }
    TreeNode MakeNode(string key,string text,bool value,string tip){return new TreeNode(text){Name=key,Tag=key,Checked=value,ToolTipText=tip};}
    void RefreshResources(bool force){
        if(!force&&(DateTime.UtcNow-lastList).TotalSeconds<2)return;lastList=DateTime.UtcNow;
        Frame f=engine.Latest;bool changed=false;
        foreach(string cls in engine.CatalogClasses)if(!knownClasses.ContainsKey(cls)){knownClasses[cls]=Catalog.Label(cls);changed=true;}
        foreach(Resource a in f.Resources)knownClasses[a.ClassName]=a.Label;
        if(engine.CatalogClasses.Length>0) {
            HashSet<string> live=new HashSet<string>(f.Resources.Select(a=>a.ClassName),StringComparer.OrdinalIgnoreCase);
            HashSet<string> world=new HashSet<string>(engine.CatalogClasses,StringComparer.OrdinalIgnoreCase);
            string[] stale=knownClasses.Keys.Where(c=>!world.Contains(c)&&!live.Contains(c)).ToArray();
            foreach(string c in stale){knownClasses.Remove(c);changed=true;}
        }
        if(changed||knownClasses.Count!=current.KnownResourceClasses.Count){current.KnownResourceClasses=knownClasses.Keys.OrderBy(c=>c).ToList();Save();}
        string query=search.Text.Trim();var counts=f.Resources.GroupBy(a=>a.ClassName).ToDictionary(g=>g.Key,g=>g.ToArray());
        string[] classes=knownClasses.Keys.Where(cls=>query.Length==0||(Catalog.ItemLabel(cls)+" "+Catalog.FormLabel(Catalog.Form(cls))+" "+Catalog.CategoryLabel(Catalog.Group(Catalog.Category(cls)))+" "+cls).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).OrderBy(Catalog.ItemLabel).ThenBy(c=>c).ToArray();
        string sig=Files.Json.Serialize(new{classes=classes,counts=counts.Select(c=>new{c.Key,n=c.Value.Length}),ores=current.Ores,plant=current.Plants,tech=current.Tech,organic=current.Organic,other=current.Other,forms=current.HiddenForms,hidden=current.HiddenClasses});
        if(!force&&sig==lastSignature)return;lastSignature=sig;
        HashSet<string> expanded=new HashSet<string>(Nodes(resources.Nodes).Where(n=>n.IsExpanded).Select(n=>n.Name));string selected=resources.SelectedNode==null?"":resources.SelectedNode.Name;bool first=resources.Nodes.Count==0;
        populating=true;resources.BeginUpdate();try{
            resources.Nodes.Clear();
            foreach(string cat in Catalog.Groups){
                string[] items=classes.Where(cls=>Catalog.Group(Catalog.Category(cls))==cat).ToArray();bool on=current.CategoryEnabled(cat);
                TreeNode parent=MakeNode("cat:"+cat,Catalog.CategoryLabel(cat)+" · 总开关"+(on?"":" [已关闭]"),on,"此总开关控制全部类型和物品，自定义规则同样受控。关闭时保留下级选择。");resources.Nodes.Add(parent);
                foreach(string form in cat=="ore"?new[]{"small","medium","large"}:new[]{"items"}){
                    string fk=cat+":"+form;bool formOn=!current.HiddenForms.Contains(fk);TreeNode type=MakeNode("form:"+fk,Catalog.FormLabel(form)+(formOn?"":" [已关闭]"),formOn,"控制本类型全部物品；中矿按 ResourceNode、大矿脉按 ResourceDeposit 类识别。");parent.Nodes.Add(type);
                    foreach(string cls in items.Where(c=>Catalog.Form(c)==form)){
                        Resource[] found;counts.TryGetValue(cls,out found);bool enabledItem=!current.HiddenClasses.Contains(cls,StringComparer.OrdinalIgnoreCase);string details=found==null?"未加载":found.Length+" 个 · "+found.Min(a=>a.Distance).ToString("0.0")+"m";
                        TreeNode leaf=MakeNode("item:"+cls,Catalog.ItemLabel(cls)+"  ·  "+details,enabledItem,cls+"\n"+(!on?"分类总开关已关闭":!formOn?"类型开关已关闭":enabledItem?"显示已开启":"物品已关闭"));
                        if(!on||!formOn||!enabledItem)leaf.ForeColor=Color.FromArgb(126,148,160);type.Nodes.Add(leaf);
                    }
                    if(type.Nodes.Count==0)type.Nodes.Add(new TreeNode("当前尚未发现物品"){ForeColor=Color.Gray});
                    if(first||expanded.Contains(type.Name))type.Expand();
                }
                if(first||expanded.Contains(parent.Name))parent.Expand();
            }
            TreeNode active=Nodes(resources.Nodes).FirstOrDefault(n=>n.Name==selected);if(active!=null)resources.SelectedNode=active;
        }finally{resources.EndUpdate();populating=false;}
        selectionInfo.Text=classes.Length+" 种独立物品 · "+f.Resources.Length+" 个资源点 · 勾选受上级总开关控制";
    }
    internal void VerifyFilters(){
        Settings before=current.Clone();string query=search.Text;List<string> tests=new List<string>();
        Action<bool,string> check=delegate(bool ok,string name){if(!ok)throw new Exception("Filter UI: "+name);tests.Add(name);};
        try{
            search.Text="";RefreshResources(true);
            Resource target=engine.Latest.Resources.First(a=>Catalog.Group(a.Category)=="ore");
            string cls=target.ClassName,form=Catalog.FormKey(cls);
            current.HiddenClasses.Clear();current.HiddenForms.Clear();current.Ores=true;current.Rules.Add(new Rule(Catalog.Label(cls),"test","#FFFFFF"));Save();SyncCategoryChecks();RefreshResources(true);
            resources.Nodes["cat:ore"].Checked=false;
            check(!checks["ore"].Checked&&!engine.Latest.Resources.Where(a=>Catalog.Group(a.Category)=="ore").Any(a=>Catalog.Allowed(a,current)),"tree master OFF overrides rules and syncs display tab");
            checks["ore"].Checked=true;
            check(resources.Nodes["cat:ore"].Checked&&Catalog.Allowed(target,current),"display master ON syncs tree");
            resources.Nodes.Find("form:"+form,true)[0].Checked=false;
            check(!Catalog.Allowed(target,current),"type OFF hides target");
            resources.Nodes.Find("form:"+form,true)[0].Checked=true;
            resources.Nodes.Find("item:"+cls,true)[0].Checked=false;
            check(!Catalog.Allowed(target,current),"single item OFF hides target");
            Resource sibling=engine.Latest.Resources.FirstOrDefault(a=>Catalog.Group(a.Category)=="ore"&&a.ClassName!=cls);
            check(sibling!=null&&Catalog.Allowed(sibling,current),"other mineral size/material remains ON");
            Settings saved=Files.Load();check(saved.HiddenClasses.Contains(cls)&&saved.Ores,"item choice persisted");
            resources.Nodes["cat:ore"].Checked=false;resources.Nodes["cat:ore"].Checked=true;
            check(!Catalog.Allowed(target,current),"master roundtrip preserves item OFF");
            search.Text=Catalog.Label(cls);SetVisibleChecks(false);check(!Catalog.Allowed(target,current),"search batch OFF");
            Files.WriteJson("evidence/filter-ui-verification.json",new{passed=true,checks=tests,item=cls,type=form,classes=knownClasses.Keys.ToArray()});
        }catch(Exception e){Files.WriteJson("evidence/filter-ui-verification.json",new{passed=false,checks=tests,error=e.ToString()});throw;}
        finally{current=before;search.Text=query;LoadSettings();Save();RefreshResources(true);ShowPage(2);menuShow();}
    }
    void menuShow(){ShowMenu();}
    void BuildRules(Panel page){
        Label hint=new Label{Dock=DockStyle.Top,Height=58,Text="规则调整名称、形状、颜色和距离；仍受分类、类型、物品开关控制。\n关键词支持中文名 / 英文类名，逗号表示任一匹配。编辑后点击“保存规则”。",ForeColor=Color.FromArgb(163,197,211)};
        rules.Dock=DockStyle.Fill;rules.BackgroundColor=Color.FromArgb(20,35,46);rules.BorderStyle=BorderStyle.None;rules.AutoGenerateColumns=false;rules.AllowUserToAddRows=false;rules.RowHeadersVisible=false;rules.SelectionMode=DataGridViewSelectionMode.FullRowSelect;rules.MultiSelect=false;rules.RowTemplate.Height=32;
        rules.EnableHeadersVisualStyles=false;rules.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(29,53,67);rules.ColumnHeadersDefaultCellStyle.ForeColor=ForeColor;rules.DefaultCellStyle.BackColor=Color.FromArgb(22,39,52);rules.DefaultCellStyle.ForeColor=ForeColor;rules.DefaultCellStyle.SelectionBackColor=Color.FromArgb(39,88,108);rules.DefaultCellStyle.SelectionForeColor=Color.White;rules.GridColor=Color.FromArgb(41,65,79);
        rules.Columns.Add(new DataGridViewCheckBoxColumn{Name="enabled",HeaderText="开",Width=36});
        rules.Columns.Add(new DataGridViewTextBoxColumn{Name="keyword",HeaderText="关键词",Width=170});rules.Columns.Add(new DataGridViewTextBoxColumn{Name="label",HeaderText="显示名称",Width=90});
        DataGridViewComboBoxColumn shapeColumn=new DataGridViewComboBoxColumn{Name="shape",HeaderText="形状",Width=88,FlatStyle=FlatStyle.Flat};shapeColumn.Items.AddRange("跟随全局","点","菱形","图标");rules.Columns.Add(shapeColumn);
        rules.Columns.Add(new DataGridViewTextBoxColumn{Name="color",HeaderText="颜色",Width=85});rules.Columns.Add(new DataGridViewTextBoxColumn{Name="range",HeaderText="距离",Width=55});rules.Columns.Add(new DataGridViewTextBoxColumn{Name="icon",HeaderText="图标文件",Width=160,ReadOnly=true});
        rules.DataError+=delegate(object sender,DataGridViewDataErrorEventArgs e){e.ThrowException=false;};
        rules.CellDoubleClick+=delegate(object sender,DataGridViewCellEventArgs e){if(e.RowIndex>=0&&e.ColumnIndex==4)ChooseColor();};
        FlowLayoutPanel actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=114,Padding=new Padding(0,8,0,0)};
        Button add=Button("添加规则",delegate{rules.Rows.Add(true,"","","跟随全局","#70E1F2",0,"");});add.Width=100;actions.Controls.Add(add);
        Button remove=Button("删除选中",delegate{if(rules.CurrentRow!=null)rules.Rows.Remove(rules.CurrentRow);SaveRules();});remove.Width=100;actions.Controls.Add(remove);
        Button color=Button("选择颜色",delegate{ChooseColor();});color.Width=100;actions.Controls.Add(color);
        Button icon=Button("导入 PNG 图标",delegate{ImportIcon();});icon.Width=130;actions.Controls.Add(icon);
        Button save=Button("保存规则",delegate{SaveRules();});save.Width=100;actions.Controls.Add(save);
        Button presets=Button("添加矿物预设",delegate{foreach(string key in new[]{"Titanium","Copper","Quartz","Silver","Gold","Lithium","Diamond","Salt"}){if(!rules.Rows.Cast<DataGridViewRow>().Any(row=>Convert.ToString(row.Cells[1].Value).Equals(key,StringComparison.OrdinalIgnoreCase)))rules.Rows.Add(true,key,Catalog.Label(key),"跟随全局",ColorTranslator.ToHtml(Catalog.ColorFor(Catalog.Category(key))),0,"");}SaveRules();});presets.Width=130;actions.Controls.Add(presets);
        Button techSite=Button("添加生物实验室",delegate{if(!rules.Rows.Cast<DataGridViewRow>().Any(row=>Convert.ToString(row.Cells[1].Value).Equals("BP_BioLab",StringComparison.OrdinalIgnoreCase)))rules.Rows.Add(true,"BP_BioLab","生物实验室","跟随全局","#B9A3FF",0,"");SaveRules();});techSite.Width=140;actions.Controls.Add(techSite);
        Button clear=Button("清除选中图标",delegate{if(rules.CurrentRow!=null){rules.CurrentRow.Cells[6].Value="";SaveRules();}});clear.Width=130;actions.Controls.Add(clear);
        page.Controls.Add(rules);page.Controls.Add(actions);page.Controls.Add(hint);
    }
    void AddRule(string cls,string label){
        rules.Rows.Add(true,cls,label,"跟随全局",ColorTranslator.ToHtml(Catalog.ColorFor(Catalog.Category(cls))),0,"");SaveRules();
        ShowPage(3);rules.CurrentCell=rules.Rows[rules.Rows.Count-1].Cells[1];
    }
    internal void AddTechSiteRule(){
        foreach(string cls in engine.TechCatalog)AddRule(cls,Catalog.Label(cls));
        ShowPage(3);
    }
    void SaveRules(){
        rules.EndEdit();List<Rule> list=new List<Rule>();
        foreach(DataGridViewRow row in rules.Rows){int distance;int.TryParse(Convert.ToString(row.Cells[5].Value),out distance);string key=Convert.ToString(row.Cells[1].Value).Trim();if(key.Length==0)continue;
            list.Add(new Rule{Enabled=Convert.ToBoolean(row.Cells[0].Value??true),Keyword=key,Label=Convert.ToString(row.Cells[2].Value),Shape=Convert.ToString(row.Cells[3].Value),Color=Convert.ToString(row.Cells[4].Value),Distance=distance,Icon=Convert.ToString(row.Cells[6].Value)});
        }current.Rules=list;Save();if(RescanRequested!=null)RescanRequested();
    }
    void ChooseColor(){if(rules.CurrentRow==null)return;using(ColorDialog d=new ColorDialog()){d.FullOpen=true;d.Color=Files.ParseColor(Convert.ToString(rules.CurrentRow.Cells[4].Value),Color.Cyan);if(d.ShowDialog(this)==DialogResult.OK){rules.CurrentRow.Cells[4].Value=ColorTranslator.ToHtml(d.Color);SaveRules();}}}
    void ImportIcon(){
        if(rules.CurrentRow==null)return;
        using(OpenFileDialog d=new OpenFileDialog()){d.Filter="图片 (*.png;*.jpg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp";d.Title="选择物资图标";
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            try{string rel="icons/"+Guid.NewGuid().ToString("N")+".png";using(Image im=Image.FromFile(d.FileName)){
                if(im.Width>8192||im.Height>8192)throw new InvalidDataException("图标边长上限为 8192 像素");
                using(Bitmap b=new Bitmap(96,96)){using(Graphics g=Graphics.FromImage(b)){g.Clear(Color.Transparent);g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;float ratio=Math.Min(96f/im.Width,96f/im.Height);g.DrawImage(im,(96-im.Width*ratio)/2,(96-im.Height*ratio)/2,im.Width*ratio,im.Height*ratio);}b.Save(Files.PathOf(rel),ImageFormat.Png);}
            }rules.CurrentRow.Cells[6].Value=rel;rules.CurrentRow.Cells[3].Value="图标";SaveRules();}
            catch(Exception e){MessageBox.Show(this,e.Message,"图标导入",MessageBoxButtons.OK,MessageBoxIcon.Information);}
        }
    }
    void UpdateStatus(){
        Frame f=engine.Latest;
        visualStatus.Text=f.Camera==null?f.Status:f.VisualStatus;
        craftStatus.Text=f.Camera==null?f.Status:f.CraftStatus;pickupStatus.Text=f.Camera==null?f.Status:f.PickupStatus;
        movementStatus.Text=f.Camera==null?f.Status:f.MovementStatus;
        longArmStatus.Text=f.Camera==null?f.Status:f.LongArmStatus;
        autoPickupStatus.Text=f.Camera==null?f.Status:f.AutoPickupStatus;
        status.Text=f.Status+(f.Camera==null?"":"  ·  "+f.Resources.Length+" 个资源点  ·  "+f.ScanMs+"ms / 扫描"+(engine.SeededMap.Length>0?"  ·  地图 "+engine.SeededMap.Length+" 点":"")+(f.FilteredUnlocked>0?"  ·  已隐藏 "+f.FilteredUnlocked+" 个已解锁科技":""));
        string componentCapacity=f.BackpackCapacity>0?f.BackpackCapacity+" 格":"--";
        string containerCapacity=f.BackpackContainerCapacity>0?f.BackpackContainerCapacity+" 格":"--";
        string targetCapacity=f.BackpackTarget>0?f.BackpackTarget+" 格":"未设置";
        int liveCapacity=Math.Max(f.BackpackCapacity,f.BackpackContainerCapacity);
        if(backpackPending>0){
            if((f.BackpackTarget==backpackPending&&f.BackpackCapacity==backpackPending)||DateTime.UtcNow>=backpackPendingUntil)backpackPending=0;
        }
        if(backpackPending==0&&liveCapacity>0&&!backpackCapacity.Focused){int live=Math.Max(5,Math.Min(500,liveCapacity));if((int)backpackCapacity.Value!=live)backpackCapacity.Value=live;}
        backpackStatus.Text=(current.BackpackEnabled?"已启用":"未启用")+" · 组件 "+componentCapacity+" · 容器 "+containerCapacity+" · 目标 "+targetCapacity+(string.IsNullOrEmpty(f.BackpackStatus)?"":" · "+f.BackpackStatus);
        string health=f.PlayerMaxHealth>0?f.PlayerHealth.ToString("0")+" / "+f.PlayerMaxHealth.ToString("0"):"--";
        string oxygen=f.PlayerMaxOxygen>0?f.PlayerOxygen.ToString("0")+" / "+f.PlayerMaxOxygen.ToString("0"):"--";
        attributeStatus.Text="生命 "+health+" · 氧气 "+oxygen+" · 食物 "+f.PlayerFood.ToString("0")+" · 水分 "+f.PlayerWater.ToString("0")
            +(string.IsNullOrEmpty(f.AttributeStatus)?"":" · "+f.AttributeStatus)
            +(string.IsNullOrEmpty(f.BatteryStatus)?"":" · "+f.BatteryStatus);
    }
    internal void ShowMenu(){Show();WindowState=FormWindowState.Normal;Activate();BringToFront();Native.Foreground(Handle);UpdateStatus();RefreshResources(true);}
    internal void ShowMap(){ShowMenu();ShowPage(1);map.Invalidate();}
    internal void ShowMemory(){ShowMenu();ShowPage(4);}
    internal void ShowVisual(){ShowMenu();ShowPage(5);}
    internal void ShowPickup(){ShowMenu();ShowPage(6);}
    internal void ApplyVisualPreset(bool enabled){SetVisualPreset(enabled);}
    internal void VerifyVisualUi(){
        verifyingVisualUi=true;
        SetVisualPreset(true);
        if(!current.VisualBrighten||!current.VisualExposure||!current.VisualClearWater||!current.VisualNoVignette||!current.VisualNoMotionBlur||!current.VisualLowBloom)throw new Exception("Visual preset controls failed");
        visualGamma.Value=3.4m;visualExposureBias.Value=2.25m;
        if(current.VisualGamma!=340||current.VisualExposureBias!=225)throw new Exception("Visual numeric controls failed");
        visualBrighten.Checked=false;
        if(current.VisualBrighten||!current.VisualExposure||!current.VisualClearWater)throw new Exception("Independent visual switches failed");
        SetVisualPreset(false);if(VisualEnhancer.Active(current))throw new Exception("Visual reset controls failed");
        ShowVisual();PerformLayout();pages[5].PerformLayout();
        using(Bitmap image=new Bitmap(Width,Height)){DrawToBitmap(image,new Rectangle(0,0,Width,Height));image.Save(Files.PathOf("evidence/visual-menu.png"),ImageFormat.Png);}
        Files.WriteJson("evidence/visual-ui-test.json",new{passed=true,checks=new[]{"sixth navigation page","six preset toggles","gamma and EV numeric events","independent visual toggle","reset all","settings file untouched"}});
        Hide();
    }
    internal void VerifyEconomyUi(){
        verifyingVisualUi=true;Settings original=current.Clone();
        SetEconomy(true,true,5);if(!current.NoCraftMaterials||!current.PickupMultiplierEnabled||current.PickupMultiplier!=5)throw new Exception("Economy controls failed");
        pickupMultiplier.Value=7;if(current.PickupMultiplier!=7)throw new Exception("Pickup numeric event failed");
        noCraftMaterials.Checked=false;if(current.NoCraftMaterials||!current.PickupMultiplierEnabled)throw new Exception("Economy switches coupled");
        SetEconomy(false,false,1);if(current.NoCraftMaterials||current.PickupMultiplierEnabled||current.PickupMultiplier!=1)throw new Exception("Economy reset failed");
        original.NoCraftMaterials=current.NoCraftMaterials;original.PickupMultiplierEnabled=current.PickupMultiplierEnabled;original.PickupMultiplier=current.PickupMultiplier;
        if(Files.Json.Serialize(original)!=Files.Json.Serialize(current))throw new Exception("Unrelated settings changed");
        ShowMemory();PerformLayout();pages[4].PerformLayout();FlowLayoutPanel body=(FlowLayoutPanel)noCraftMaterials.Parent;body.PerformLayout();body.AutoScrollPosition=new Point(0,noCraftMaterials.Top-40);
        using(Bitmap image=new Bitmap(Width,Height)){DrawToBitmap(image,new Rectangle(0,0,Width,Height));image.Save(Files.PathOf("evidence/economy-menu.png"),ImageFormat.Png);}
        Files.WriteJson("evidence/economy-ui-test.json",new{passed=true,checks=new[]{"no-materials checkbox","pickup enable checkbox","custom integer multiplier","independent controls","reset to vanilla","unrelated settings preserved","settings file untouched"}});Hide();
    }
    internal void VerifyMovementUi(){
        verifyingVisualUi=true;Settings original=current.Clone();
        SetMovement(true,175,true,20,true);
        if(!current.CustomMoveSpeedEnabled||current.MoveSpeedPercent!=175||!current.CustomDashDistanceEnabled||current.DashDistanceMeters!=20||!current.CustomDashNoCooldown)throw new Exception("Movement controls failed");
        dashNoCooldown.Checked=false;
        if(current.CustomDashNoCooldown||!current.CustomDashDistanceEnabled)throw new Exception("No-cooldown switch coupled");
        moveSpeed.Value=2.35m;dashDistance.Value=37;
        if(current.MoveSpeedPercent!=235||current.DashDistanceMeters!=37)throw new Exception("Movement numeric events failed");
        customMoveSpeed.Checked=false;
        if(current.CustomMoveSpeedEnabled||!current.CustomDashDistanceEnabled)throw new Exception("Movement switches coupled");
        SetMovement(true,0,true,1000,true);
        if(current.MoveSpeedPercent!=10||current.DashDistanceMeters!=100||!current.CustomDashNoCooldown)throw new Exception("Movement bounds failed");
        SetMovement(false,100,false,10,false);
        if(current.CustomMoveSpeedEnabled||current.CustomDashDistanceEnabled||current.CustomDashNoCooldown||current.MoveSpeedPercent!=100||current.DashDistanceMeters!=10)throw new Exception("Movement reset failed");
        original.CustomMoveSpeedEnabled=current.CustomMoveSpeedEnabled;original.MoveSpeedPercent=current.MoveSpeedPercent;
        original.CustomDashDistanceEnabled=current.CustomDashDistanceEnabled;original.DashDistanceMeters=current.DashDistanceMeters;
        original.CustomDashNoCooldown=current.CustomDashNoCooldown;
        if(Files.Json.Serialize(original)!=Files.Json.Serialize(current))throw new Exception("Unrelated movement settings changed");
        ShowMemory();PerformLayout();pages[4].PerformLayout();FlowLayoutPanel body=(FlowLayoutPanel)customMoveSpeed.Parent;body.PerformLayout();body.AutoScrollPosition=new Point(0,customMoveSpeed.Top-40);
        using(Bitmap image=new Bitmap(Width,Height)){DrawToBitmap(image,new Rectangle(0,0,Width,Height));image.Save(Files.PathOf("evidence/movement-menu.png"),ImageFormat.Png);}
        Files.WriteJson("evidence/movement-ui-test.json",new{passed=true,checks=new[]{"memory movement section","independent enable switches","speed percent/decimal conversion","dash distance meters","dash no-cooldown switch","numeric change events","bounds","reset to original switches and default values","unrelated settings preserved","settings file untouched"}});Hide();
    }
    internal void VerifyLongArmUi(){
        verifyingVisualUi=true;Settings original=current.Clone();
        SetLongArm(true,120);
        if(!current.LongArmEnabled||current.LongArmMeters!=120)throw new Exception("Long arm controls failed");
        longArmMeters.Value=37;
        if(current.LongArmMeters!=37)throw new Exception("Long arm numeric event failed");
        SetLongArm(true,9999);
        if(current.LongArmMeters!=2000)throw new Exception("Long arm upper bound failed");
        SetLongArm(true,0);
        if(current.LongArmMeters!=2)throw new Exception("Long arm lower bound failed");
        SetLongArm(false,50);
        if(current.LongArmEnabled||current.LongArmMeters!=50)throw new Exception("Long arm reset failed");
        original.LongArmEnabled=current.LongArmEnabled;original.LongArmMeters=current.LongArmMeters;
        if(Files.Json.Serialize(original)!=Files.Json.Serialize(current))throw new Exception("Unrelated long arm settings changed");
        ShowMemory();PerformLayout();pages[4].PerformLayout();FlowLayoutPanel body=(FlowLayoutPanel)longArm.Parent;body.PerformLayout();body.AutoScrollPosition=new Point(0,longArm.Top-40);
        using(Bitmap image=new Bitmap(Width,Height)){DrawToBitmap(image,new Rectangle(0,0,Width,Height));image.Save(Files.PathOf("evidence/longarm-menu.png"),ImageFormat.Png);}
        Files.WriteJson("evidence/longarm-ui-test.json",new{passed=true,checks=new[]{"memory long arm section","enable switch","distance meters numeric event","bounds 2..2000","reset to vanilla","unrelated settings preserved","settings file untouched"}});Hide();
    }
    internal void VerifyAutoPickupUi(){
        verifyingVisualUi=true;Settings original=current.Clone();
        SetAutoPickup(true,45,"左键");
        if(!current.AutoPickupEnabled||current.AutoPickupMeters!=45||current.AutoPickupKey!="左键")throw new Exception("Auto pickup controls failed");
        autoPickupMeters.Value=autoPickupMeters.Minimum;
        if(current.AutoPickupMeters!=3)throw new Exception("Auto pickup lower bound failed");
        autoPickupMeters.Value=autoPickupMeters.Maximum;
        if(current.AutoPickupMeters!=300)throw new Exception("Auto pickup upper bound failed");
        SetAutoPickup(true,45,"右键");
        if(current.AutoPickupKey!="右键")throw new Exception("Auto pickup key event failed");
        autoPickupList.SetItemChecked(1,false);ApplyAutoPickup();
        if(current.AutoPickupClasses.Contains(AutoPickupCatalog.Classes[1]))throw new Exception("Auto pickup list uncheck failed");
        autoPickupList.SetItemChecked(1,true);ApplyAutoPickup();
        if(!current.AutoPickupClasses.Contains(AutoPickupCatalog.Classes[1]))throw new Exception("Auto pickup list recheck failed");
        SetAutoPickup(false,30,"E");
        if(current.AutoPickupEnabled||current.AutoPickupMeters!=30||current.AutoPickupKey!="E")throw new Exception("Auto pickup reset failed");
        original.AutoPickupEnabled=current.AutoPickupEnabled;original.AutoPickupMeters=current.AutoPickupMeters;original.AutoPickupKey=current.AutoPickupKey;
        if(Files.Json.Serialize(original)!=Files.Json.Serialize(current))throw new Exception("Unrelated auto pickup settings changed");
        ShowPickup();PerformLayout();pages[6].PerformLayout();FlowLayoutPanel body=(FlowLayoutPanel)autoPickup.Parent;body.PerformLayout();body.AutoScrollPosition=new Point(0,autoPickup.Top-40);
        using(Bitmap image=new Bitmap(Width,Height)){DrawToBitmap(image,new Rectangle(0,0,Width,Height));image.Save(Files.PathOf("evidence/autopickup-menu.png"),ImageFormat.Png);}
        Files.WriteJson("evidence/autopickup-ui-test.json",new{passed=true,checks=new[]{"memory auto pickup section","enable switch","range meters numeric event","bounds 3..300","key selection","reset","unrelated settings preserved","settings file untouched"}});Hide();
    }
    internal void VerifyMemoryUi(){
        verifyingVisualUi=true;Settings original=current.Clone();
        engine.Latest=new Frame{BackpackCapacity=23,BackpackContainerCapacity=23,BackpackStatus="已找到玩家背包"};
        UpdateStatus();
        if(backpackCapacity.Value!=23)throw new Exception("Vanilla capacity not reflected");
        if(backpackEnabled.Checked||current.BackpackEnabled)throw new Exception("Custom capacity should default off");
        if(backpackStatus.Text.IndexOf("未启用",StringComparison.Ordinal)<0)throw new Exception("Disabled state not shown");
        engine.Latest=new Frame{BackpackCapacity=23,BackpackContainerCapacity=41,BackpackStatus="组件 23 / 容器 41"};
        UpdateStatus();
        if(backpackCapacity.Value!=41)throw new Exception("Upgraded container capacity not reflected");
        if(backpackStatus.Text.IndexOf("组件 23",StringComparison.Ordinal)<0)throw new Exception("Component capacity not shown");
        engine.Latest=new Frame{BackpackCapacity=37,BackpackContainerCapacity=-1,BackpackStatus=""};
        UpdateStatus();
        if(backpackCapacity.Value!=37)throw new Exception("Component-only capacity not reflected");
        backpackCapacity.Value=60;ApplyBackpackCapacity(60);
        if(current.BackpackCapacity!=60)throw new Exception("Apply did not store target");
        if(!backpackEnabled.Checked||!current.BackpackEnabled)throw new Exception("Apply did not enable custom capacity");
        engine.Latest=new Frame{BackpackCapacity=23,BackpackContainerCapacity=23,BackpackTarget=0,BackpackStatus=""};
        UpdateStatus();
        if(backpackCapacity.Value!=60)throw new Exception("Pending apply was overwritten by a stale read");
        engine.Latest=new Frame{BackpackCapacity=60,BackpackContainerCapacity=60,BackpackTarget=60,BackpackStatus="已写入 23 → 60"};
        UpdateStatus();
        if(backpackCapacity.Value!=60)throw new Exception("Applied target was rewritten");
        ShowMemory();PerformLayout();pages[4].PerformLayout();
        using(Bitmap image=new Bitmap(Width,Height)){DrawToBitmap(image,new Rectangle(0,0,Width,Height));image.Save(Files.PathOf("evidence/memory-menu.png"),ImageFormat.Png);}
        backpackEnabled.Checked=false;
        if(current.BackpackEnabled)throw new Exception("Disable switch did not turn off custom capacity");
        engine.Latest=new Frame{BackpackCapacity=23,BackpackContainerCapacity=23,BackpackTarget=0,BackpackStatus="已关闭自定义容量 · 已恢复 23 格"};
        UpdateStatus();
        if(backpackCapacity.Value!=23)throw new Exception("Disabled capacity did not follow restored game capacity");
        if(backpackStatus.Text.IndexOf("未启用",StringComparison.Ordinal)<0)throw new Exception("Disabled state not shown after toggle");
        original.BackpackCapacity=current.BackpackCapacity;
        if(Files.Json.Serialize(original)!=Files.Json.Serialize(current))throw new Exception("Unrelated settings changed");
        Files.WriteJson("evidence/memory-ui-test.json",new{passed=true,checks=new[]{"vanilla 23 shown from live read","custom capacity defaults off","upgraded container capacity shown","component-only fallback","apply stores target and enables switch","pending apply survives stale read","applied target not rewritten","disable switch restores game capacity","unrelated settings preserved","settings file untouched"}});
        Hide();
    }
    protected override void Dispose(bool disposing){if(disposing)statusTimer.Dispose();base.Dispose(disposing);}
}
}

