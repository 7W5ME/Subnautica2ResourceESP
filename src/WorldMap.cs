using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Drawing.Text;
using System.Windows.Forms;

namespace SN2ESP {
internal sealed class WorldMap:Control {
    static readonly double[] Steps={5,10,20,50,100,200,500,1000,2000,5000,10000,20000,50000};
    static readonly string[] PoiCategories={"lifepod","wreck","base","poi","alien","blackbox","bio","bloom","angel","leviathan"};
    static readonly string[] PoiNames={"救生舱","沉船","基地","兴趣点","外星","黑匣子","改造舱","绽放点","天使梳","利维坦"};
    const float LegendHeight=56f;
    readonly Engine engine;
    readonly Func<Settings> getSettings;
    readonly Timer timer=new Timer();
    readonly List<V3> trail=new List<V3>();
    readonly HashSet<string> hiddenPoiCategories=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,RectangleF> poiLegendHits=new Dictionary<string,RectangleF>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<ulong,RectangleF> teammateHitsByPawn=new Dictionary<ulong,RectangleF>();
    readonly Font titleFont,bodyFont,smallFont;
    float zoom=1f,panX,panY;
    bool followPlayer=true,showSeeded=true,showLoaded=true,showPois=true,showRegions=true;
    internal bool ShowTeammates {
        get { return showTeammates; }
        set { showTeammates=value;Invalidate(); }
    }
    bool showTeammates=true;
    RectangleF world=new RectangleF(-50000,-50000,100000,100000);
    int worldCount=-1;
    bool dragging;
    Point dragStart;
    float dragPanX,dragPanY;
    string hoverText="";
    PointF hoverAt;
    DateTime lastTrail=DateTime.MinValue;

    internal WorldMap(Engine engine,Func<Settings> settings) {
        this.engine=engine;getSettings=settings;
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        DoubleBuffered=true;BackColor=Color.FromArgb(8,13,19);ForeColor=Color.FromArgb(225,238,244);
        titleFont=new Font("Microsoft YaHei UI",10,FontStyle.Bold);
        bodyFont=new Font("Microsoft YaHei UI",8.5f);
        smallFont=new Font("Microsoft YaHei UI",7.5f);
        timer.Interval=50;timer.Tick+=delegate{if(Visible){Track();Invalidate();}};
        VisibleChanged+=delegate{if(Visible){UpdateWorld(true);timer.Start();}else timer.Stop();};
    }

    internal bool ShowSeeded { get { return showSeeded; } set { showSeeded=value;Invalidate(); } }
    internal bool ShowLoaded { get { return showLoaded; } set { showLoaded=value;Invalidate(); } }
    internal bool ShowPois { get { return showPois; } set { showPois=value;Invalidate(); } }
    internal bool ShowRegions { get { return showRegions; } set { showRegions=value;Invalidate(); } }
    internal string[] HiddenPoiCategories {
        get {
            List<string> list=new List<string>();
            foreach(string category in PoiCategories)if(hiddenPoiCategories.Contains(category))list.Add(category);
            return list.ToArray();
        }
    }

    static string PoiGroupKey(string group) {
        switch(group) {
            case "Locations::Abandoned Base":return "base";
            case "Locations::Alien Structure":return "alien";
            case "Locations::Lifepod":return "lifepod";
            case "Locations::Point of Interest":return "poi";
            case "Locations::Wreck":return "wreck";
            case "Communications::Blackbox":return "blackbox";
            default:return null;
        }
    }

    internal int ApplySn2MapConfig(string path) {
        Dictionary<string,object> root=Files.Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
        object raw;
        if(root==null||!root.TryGetValue("categoryVisible",out raw)||!(raw is Dictionary<string,object>))
            throw new InvalidDataException("缺少 categoryVisible 节点，不是 sn2map 用户配置");
        Dictionary<string,object> visible=(Dictionary<string,object>)raw;
        int applied=0;
        foreach(KeyValuePair<string,object> pair in visible) {
            string key=PoiGroupKey(pair.Key);
            if(key==null)continue;
            applied++;
            bool on=pair.Value is bool&&(bool)pair.Value;
            if(on)hiddenPoiCategories.Remove(key);else hiddenPoiCategories.Add(key);
        }
        Files.Log("sn2map config: applied="+applied+" hidden="+string.Join(",",HiddenPoiCategories));
        Invalidate();
        return applied;
    }

    internal bool TogglePoiCategory(string category) {
        bool visible=hiddenPoiCategories.Contains(category);
        if(visible)hiddenPoiCategories.Remove(category);else hiddenPoiCategories.Add(category);
        Invalidate();
        return !visible;
    }

    string PoiLegendCategoryAt(Point point) {
        foreach(KeyValuePair<string,RectangleF> pair in poiLegendHits)
            if(pair.Value.Contains(point))return pair.Key;
        return null;
    }

    internal void FitWorld(){zoom=1f;panX=panY=0;followPlayer=false;Invalidate();}
    internal void CenterPlayer(){followPlayer=true;panX=panY=0;if(zoom<4f)zoom=4f;Invalidate();}
    internal void ZoomIn(){zoom=ClampZoom(zoom*1.3f);Invalidate();}
    internal void ZoomOut(){zoom=ClampZoom(zoom/1.3f);Invalidate();}
    static float ClampZoom(float v){return Math.Max(0.5f,Math.Min(24f,v));}

    RectangleF MapArea(){return new RectangleF(12,12,Math.Max(10,Width-24),Math.Max(10,Height-24-LegendHeight));}

    void UpdateWorld(bool force){
        MapPoint[] points=engine.SeededMap;if(points==null)points=new MapPoint[0];
        if(!force&&points.Length==worldCount)return;
        worldCount=points.Length;
        Frame frame=engine.Latest;
        double minX=double.MaxValue,maxX=double.MinValue,minY=double.MaxValue,maxY=double.MinValue;
        if(points.Length>0) {
            foreach(MapPoint point in points) {
                minX=Math.Min(minX,point.Position.X);maxX=Math.Max(maxX,point.Position.X);
                minY=Math.Min(minY,point.Position.Y);maxY=Math.Max(maxY,point.Position.Y);
            }
        }
        if(engine.MapPois!=null) {
            foreach(Poi poi in engine.MapPois) {
                minX=Math.Min(minX,poi.X);maxX=Math.Max(maxX,poi.X);
                minY=Math.Min(minY,poi.Y);maxY=Math.Max(maxY,poi.Y);
            }
        }
        if(engine.MapRegions!=null) {
            foreach(MapRegion region in engine.MapRegions) {
                if(region.Points==null)continue;
                for(int i=0;i+1<region.Points.Length;i+=2) {
                    minX=Math.Min(minX,region.Points[i]);maxX=Math.Max(maxX,region.Points[i]);
                    minY=Math.Min(minY,region.Points[i+1]);maxY=Math.Max(maxY,region.Points[i+1]);
                }
            }
        }
        if(frame!=null&&frame.Player.Valid) {
            minX=Math.Min(minX,frame.Player.X);maxX=Math.Max(maxX,frame.Player.X);
            minY=Math.Min(minY,frame.Player.Y);maxY=Math.Max(maxY,frame.Player.Y);
        }
        if(minX>maxX||minY>maxY) {
            world=new RectangleF(-100000,-100000,200000,200000);
            return;
        }
        float padX=Math.Max(3000f,(float)(maxX-minX)*0.05f);
        float padY=Math.Max(3000f,(float)(maxY-minY)*0.05f);
        world=new RectangleF((float)minX-padX,(float)minY-padY,(float)(maxX-minX)+padX*2,(float)(maxY-minY)+padY*2);
    }

    float FitScale(RectangleF area){return Math.Min(area.Width/Math.Max(1f,world.Width),area.Height/Math.Max(1f,world.Height));}
    void Center(RectangleF area,out float cx,out float cy){
        Frame frame=engine.Latest;
        if(followPlayer&&frame!=null&&frame.Player.Valid){cx=(float)frame.Player.X;cy=(float)frame.Player.Y;return;}
        cx=world.X+world.Width/2+panX;cy=world.Y+world.Height/2+panY;
    }
    static PointF Project(V3 p,RectangleF area,float scale,float cx,float cy){
        return new PointF(area.Left+area.Width/2+(float)(p.X-cx)*scale,area.Top+area.Height/2-(float)(p.Y-cy)*scale);
    }
    static Color LegendColor(string category){return Catalog.ColorFor(category=="ore"?"metal":category);}
    static double PickStep(double scale,double minPixels,double maxPixels){
        foreach(double meters in Steps) {double px=meters*100*scale;if(px>=minPixels&&px<=maxPixels)return meters;}
        foreach(double meters in Steps) {if(meters*100*scale>=minPixels)return meters;}
        return Steps[Steps.Length-1];
    }
    static string FormatMeters(double value){
        if(Math.Abs(value)>=10000)return (value/1000).ToString("0.#")+"k";
        return value.ToString("0");
    }

    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        Graphics g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        UpdateWorld(false);
        RectangleF area=MapArea();
        using(LinearGradientBrush background=new LinearGradientBrush(area,Color.FromArgb(14,30,43),Color.FromArgb(5,10,16),90f))g.FillRectangle(background,area);
        using(Pen border=new Pen(Color.FromArgb(48,74,92)))g.DrawRectangle(border,area.X,area.Y,area.Width,area.Height);
        float scale=FitScale(area)*zoom;if(scale<=0)return;
        float cx,cy;Center(area,out cx,out cy);
        GraphicsState state=g.Save();g.SetClip(area);
        DrawGrid(g,area,scale,cx,cy);
        Settings settings=getSettings();if(settings==null)settings=new Settings();
        int seeded=0,loaded=0,pois=0;
        if(showRegions)DrawRegions(g,area,scale,cx,cy);
        if(showSeeded)seeded=DrawSeeded(g,area,scale,cx,cy,settings);
        if(showLoaded)loaded=DrawLoaded(g,area,scale,cx,cy,settings);
        if(showPois)pois=DrawPois(g,area,scale,cx,cy);
        DrawTrail(g,area,scale,cx,cy);
        if(showTeammates)DrawTeammates(g,area,scale,cx,cy);else if(teammateHitsByPawn.Count>0)teammateHitsByPawn.Clear();
        DrawPlayer(g,area,scale,cx,cy);
        g.Restore(state);
        DrawHud(g,area,scale,cx,cy,settings,seeded,loaded,pois);
        DrawLegendStrip(g);
        if(hoverText.Length>0)DrawHover(g,area);
    }

    void DrawGrid(Graphics g,RectangleF area,float scale,float cx,float cy){
        double stepMeters=PickStep(scale,70,220);
        double step=stepMeters*100;
        double left=cx-(area.Width/2)/scale,right=cx+(area.Width/2)/scale;
        double top=cy+(area.Height/2)/scale,bottom=cy-(area.Height/2)/scale;
        using(Pen grid=new Pen(Color.FromArgb(26,92,130,158),1f))
        using(Pen major=new Pen(Color.FromArgb(42,100,150,180),1f))
        using(Brush label=new SolidBrush(Color.FromArgb(95,150,175,195))) {
            double start=Math.Ceiling(left/step)*step;
            for(double x=start;x<=right;x+=step) {
                float px=area.Left+area.Width/2+(float)(x-cx)*scale;
                bool axis=Math.Abs(x)<0.1;
                g.DrawLine(axis?major:grid,px,area.Top,px,area.Bottom);
                g.DrawString(FormatMeters(x/100),smallFont,label,px+2,area.Top+2);
            }
            start=Math.Ceiling(bottom/step)*step;
            for(double y=start;y<=top;y+=step) {
                float py=area.Top+area.Height/2-(float)(y-cy)*scale;
                bool axis=Math.Abs(y)<0.1;
                g.DrawLine(axis?major:grid,area.Left,py,area.Right,py);
                g.DrawString(FormatMeters(y/100),smallFont,label,area.Left+4,py-11);
            }
        }
        using(Brush north=new SolidBrush(Color.FromArgb(170,220,235,245)))
        using(StringFormat center=new StringFormat{Alignment=StringAlignment.Center}) {
            g.DrawString("N",titleFont,north,new RectangleF(area.Left+area.Width/2-10,area.Top+4,20,19),center);
        }
    }

    int DrawSeeded(Graphics g,RectangleF area,float scale,float cx,float cy,Settings settings){
        MapPoint[] points=engine.SeededMap;if(points==null||points.Length==0)return 0;
        Dictionary<string,SolidBrush> brushes=new Dictionary<string,SolidBrush>(StringComparer.Ordinal);
        foreach(string category in new[]{"metal","mineral","plant","tech","organic","other"}){
            brushes[category]=new SolidBrush(Color.FromArgb(138,LegendColor(category)));
        }
        int drawn=0;
        try {
            foreach(MapPoint point in points) {
                SolidBrush brush;if(!brushes.TryGetValue(point.Category,out brush))continue;
                PointF p=Project(point.Position,area,scale,cx,cy);
                if(p.X<area.Left||p.X>area.Right||p.Y<area.Top||p.Y>area.Bottom)continue;
                float size=zoom>=3f?3.2f:2.3f;
                g.FillRectangle(brush,p.X-size/2,p.Y-size/2,size,size);
                drawn++;
            }
        } finally {
            foreach(SolidBrush brush in brushes.Values)brush.Dispose();
        }
        return drawn;
    }

    int DrawLoaded(Graphics g,RectangleF area,float scale,float cx,float cy,Settings settings){
        Frame frame=engine.Latest;if(frame==null||frame.Resources==null)return 0;
        Dictionary<string,Pen> pens=new Dictionary<string,Pen>(StringComparer.Ordinal);
        Dictionary<string,SolidBrush> brushes=new Dictionary<string,SolidBrush>(StringComparer.Ordinal);
        foreach(string category in new[]{"metal","mineral","plant","tech","organic","other"}){
            Color color=LegendColor(category);
            pens[category]=new Pen(Color.FromArgb(220,color),1.7f);
            brushes[category]=new SolidBrush(Color.FromArgb(235,color));
        }
        int drawn=0;
        try {
            foreach(Resource resource in frame.Resources) {
                PointF p=Project(resource.Position,area,scale,cx,cy);
                if(p.X<area.Left||p.X>area.Right||p.Y<area.Top||p.Y>area.Bottom)continue;
                Pen pen;SolidBrush brush;
                if(!pens.TryGetValue(resource.Category,out pen)||!brushes.TryGetValue(resource.Category,out brush))continue;
                float radius=zoom>=4f?4.2f:3.4f;
                g.FillEllipse(brush,p.X-radius,p.Y-radius,radius*2,radius*2);
                g.DrawEllipse(pen,p.X-radius,p.Y-radius,radius*2,radius*2);
                drawn++;
            }
        } finally {
            foreach(Pen pen in pens.Values)pen.Dispose();
            foreach(SolidBrush brush in brushes.Values)brush.Dispose();
        }
        return drawn;
    }

    static Color PoiColor(string category){
        switch(category) {
            case "lifepod":return Color.FromArgb(255,192,87,24);
            case "wreck":return Color.FromArgb(255,173,173,173);
            case "base":return Color.FromArgb(255,18,144,175);
            case "poi":return Color.FromArgb(255,187,75,187);
            case "alien":return Color.FromArgb(255,53,224,192);
            case "blackbox":return Color.FromArgb(255,98,199,255);
            case "bio":return Color.FromArgb(255,120,220,140);
            case "bloom":return Color.FromArgb(255,227,200,176);
            case "angel":return Color.FromArgb(255,180,70,220);
            case "leviathan":return Color.FromArgb(255,220,64,64);
            default:return Color.FromArgb(255,200,210,220);
        }
    }
    static string PoiLabel(string category){
        switch(category) {
            case "lifepod":return "救生舱";
            case "wreck":return "沉船";
            case "base":return "废弃基地";
            case "poi":return "兴趣点";
            case "alien":return "外星结构";
            case "blackbox":return "黑匣子";
            case "bio":return "生物改造舱";
            case "bloom":return "绽放节点";
            case "angel":return "天使梳";
            case "leviathan":return "利维坦";
            default:return "兴趣点";
        }
    }

    void DrawRegions(Graphics g,RectangleF area,float scale,float cx,float cy){
        MapRegion[] regions=engine.MapRegions;if(regions==null||regions.Length==0)return;
        foreach(MapRegion region in regions) {
            double[] points=region.Points;
            if(points==null||points.Length<6)continue;
            PointF[] polygon=new PointF[points.Length/2];
            bool visible=false;
            for(int i=0;i<polygon.Length;i++) {
                polygon[i]=Project(new V3(points[i*2],points[i*2+1],0),area,scale,cx,cy);
                if(polygon[i].X>=area.Left&&polygon[i].X<=area.Right&&polygon[i].Y>=area.Top&&polygon[i].Y<=area.Bottom)visible=true;
            }
            if(!visible)continue;
            Color color=Files.ParseColor(region.Color,Color.FromArgb(120,160,180));
            using(Brush fill=new SolidBrush(Color.FromArgb(12,color)))g.FillPolygon(fill,polygon);
            using(Pen line=new Pen(Color.FromArgb(58,color),1.1f))g.DrawPolygon(line,polygon);
        }
        foreach(MapRegion region in regions) {
            double[] points=region.Points;
            if(points==null||points.Length<6)continue;
            double sx=0,sy=0;int count=points.Length/2;
            for(int i=0;i<count;i++){sx+=points[i*2];sy+=points[i*2+1];}
            PointF center=Project(new V3(sx/count,sy/count,0),area,scale,cx,cy);
            if(center.X<area.Left+20||center.X>area.Right-20||center.Y<area.Top+20||center.Y>area.Bottom-20)continue;
            Color color=Files.ParseColor(region.Color,Color.FromArgb(160,190,205));
            using(Brush shadow=new SolidBrush(Color.FromArgb(150,0,0,0)))
            using(Brush text=new SolidBrush(Color.FromArgb(150,color))) {
                g.DrawString(region.Name,smallFont,shadow,center.X+1,center.Y+1);
                g.DrawString(region.Name,smallFont,text,center.X,center.Y);
            }
        }
    }

    int DrawPois(Graphics g,RectangleF area,float scale,float cx,float cy){
        Poi[] pois=engine.MapPois;if(pois==null||pois.Length==0)return 0;
        Dictionary<string,SolidBrush> brushes=new Dictionary<string,SolidBrush>(StringComparer.Ordinal);
        Dictionary<string,Pen> outlines=new Dictionary<string,Pen>(StringComparer.Ordinal);
        foreach(Poi poi in pois) {
            if(brushes.ContainsKey(poi.Category))continue;
            Color color=PoiColor(poi.Category);
            brushes[poi.Category]=new SolidBrush(Color.FromArgb(242,color));
            outlines[poi.Category]=new Pen(Color.FromArgb(225,8,16,24),1.4f);
        }
        List<RectangleF> labels=new List<RectangleF>();
        int drawn=0;
        try {
            foreach(Poi poi in pois) {
                if(hiddenPoiCategories.Contains(poi.Category))continue;
                PointF p=Project(new V3(poi.X,poi.Y,poi.Z),area,scale,cx,cy);
                if(p.X<area.Left||p.X>area.Right||p.Y<area.Top||p.Y>area.Bottom)continue;
                SolidBrush brush=brushes[poi.Category];Pen outline=outlines[poi.Category];
                float r=zoom>=6f?6.6f:zoom>=3f?5.4f:4.4f;
                PointF[] diamond={new PointF(p.X,p.Y-r),new PointF(p.X+r,p.Y),new PointF(p.X,p.Y+r),new PointF(p.X-r,p.Y)};
                g.FillPolygon(brush,diamond);g.DrawPolygon(outline,diamond);
                drawn++;
                if(zoom<2.4f&&poi.Category!="lifepod")continue;
                string text=poi.Name;if(string.IsNullOrEmpty(text))continue;
                if(text.Length>32)text=text.Substring(0,31)+"…";
                SizeF size=g.MeasureString(text,smallFont);
                RectangleF box=new RectangleF(p.X+8,p.Y-size.Height-2,size.Width+8,size.Height+3);
                if(box.Right>area.Right||box.Bottom>area.Bottom)continue;
                bool blocked=false;
                foreach(RectangleF placed in labels)if(placed.IntersectsWith(box)){blocked=true;break;}
                if(blocked)continue;
                labels.Add(box);
                using(Brush background=new SolidBrush(Color.FromArgb(172,5,12,18)))g.FillRectangle(background,box);
                using(Pen border=new Pen(Color.FromArgb(90,PoiColor(poi.Category)),1f))g.DrawRectangle(border,box.X,box.Y,box.Width,box.Height);
                using(Brush foreground=new SolidBrush(Color.FromArgb(235,236,246,250)))g.DrawString(text,smallFont,foreground,box.X+4,box.Y+1);
            }
        } finally {
            foreach(SolidBrush brush in brushes.Values)brush.Dispose();
            foreach(Pen pen in outlines.Values)pen.Dispose();
        }
        return drawn;
    }

    void DrawTrail(Graphics g,RectangleF area,float scale,float cx,float cy){
        if(trail.Count<2)return;
        using(Pen pen=new Pen(Color.FromArgb(105,88,208,241),1.5f)){
            PointF previous=Project(trail[0],area,scale,cx,cy);
            for(int i=1;i<trail.Count;i++){
                PointF current=Project(trail[i],area,scale,cx,cy);
                g.DrawLine(pen,previous,current);previous=current;
            }
        }
    }

    void DrawTeammates(Graphics g,RectangleF area,float scale,float cx,float cy){
        Frame frame=engine.Latest;if(frame==null||frame.Teammates==null||frame.Teammates.Length==0){if(teammateHitsByPawn.Count>0)teammateHitsByPawn.Clear();return;}
        teammateHitsByPawn.Clear();
        foreach(Teammate mate in frame.Teammates) {
            PointF p=Project(mate.Position,area,scale,cx,cy);
            if(p.X<area.Left-16||p.X>area.Right+16||p.Y<area.Top-16||p.Y>area.Bottom+16)continue;
            using(Pen ring=new Pen(Color.FromArgb(130,255,170,90),1.6f))
            using(Pen outline=new Pen(Color.FromArgb(235,10,14,20),3f))
            using(Brush fill=new SolidBrush(Color.FromArgb(246,255,205,120)))
            using(Brush text=new SolidBrush(Color.FromArgb(235,255,224,160))) {
                g.DrawEllipse(outline,p.X-9,p.Y-9,18,18);
                g.FillEllipse(fill,p.X-8,p.Y-8,16,16);
                g.DrawEllipse(ring,p.X-8,p.Y-8,16,16);
                g.DrawString(string.IsNullOrEmpty(mate.Name)?"队友":mate.Name,bodyFont,text,p.X+11,p.Y-9);
            }
            teammateHitsByPawn[mate.Pawn]=new RectangleF(p.X-12,p.Y-12,24,24);
        }
    }

    void DrawPlayer(Graphics g,RectangleF area,float scale,float cx,float cy){
        Frame frame=engine.Latest;
        if(frame==null||!frame.Player.Valid){
            using(Brush brush=new SolidBrush(Color.FromArgb(180,225,235,245)))
                g.DrawString("等待玩家坐标",bodyFont,brush,area.Left+18,area.Bottom-42);
            return;
        }
        PointF p=Project(frame.Player,area,scale,cx,cy);
        if(p.X<area.Left-20||p.X>area.Right+20||p.Y<area.Top-20||p.Y>area.Bottom+20){
            using(Brush brush=new SolidBrush(Color.FromArgb(190,225,235,245)))
                g.DrawString("玩家在地图外 · 双击居中",bodyFont,brush,area.Left+18,area.Bottom-42);
            return;
        }
        double yaw=frame.Camera==null?0:frame.Camera.Yaw;
        float dx=(float)Math.Cos(yaw*Math.PI/180),dy=-(float)Math.Sin(yaw*Math.PI/180);
        float px=-dy,py=dx;
        PointF tip=new PointF(p.X+dx*14,p.Y+dy*14);
        PointF left=new PointF(p.X-dx*6+px*6,p.Y-dy*6+py*6);
        PointF right=new PointF(p.X-dx*6-px*6,p.Y-dy*6-py*6);
        PointF[] arrow={tip,left,right};
        using(Pen ring=new Pen(Color.FromArgb(120,84,220,255),1.6f))
        using(Pen outline=new Pen(Color.FromArgb(235,8,18,26),3f))
        using(Brush fill=new SolidBrush(Color.FromArgb(248,238,252,255)))
        using(Brush label=new SolidBrush(Color.FromArgb(235,238,252,255))) {
            g.DrawEllipse(ring,p.X-12,p.Y-12,24,24);
            g.DrawPolygon(outline,arrow);g.FillPolygon(fill,arrow);
            g.DrawEllipse(ring,p.X-2.2f,p.Y-2.2f,4.4f,4.4f);
            g.DrawString("你",bodyFont,label,p.X+15,p.Y-10);
        }
    }

    void DrawHud(Graphics g,RectangleF area,float scale,float cx,float cy,Settings settings,int seeded,int loaded,int pois){
        Frame frame=engine.Latest;
        V3 player=frame==null?new V3():frame.Player;
        string x=player.Valid?(player.X/100).ToString("0.0")+" m":"--";
        string y=player.Valid?(player.Y/100).ToString("0.0")+" m":"--";
        string z=player.Valid?(player.Z/100).ToString("0.0")+" m":"--";
        string heading=frame!=null&&frame.Camera!=null?(frame.Camera.Yaw.ToString("0.0")+"°"):"--";
        RectangleF left=new RectangleF(area.Left+14,area.Top+14,330,64);
        Box(g,left,Color.FromArgb(86,220,255));
        using(Brush title=new SolidBrush(Color.FromArgb(235,240,248,252)))
        using(Brush text=new SolidBrush(Color.FromArgb(205,168,194,210)))
        using(Brush accent=new SolidBrush(Color.FromArgb(235,90,218,250))) {
            g.DrawString("玩家坐标",titleFont,title,left.X+12,left.Y+7);
            g.DrawString("X "+x+"    Y "+y,bodyFont,accent,left.X+12,left.Y+27);
            g.DrawString("Z "+z+"    朝向 "+heading,bodyFont,text,left.X+12,left.Y+44);
        }
        RectangleF right=new RectangleF(area.Right-238,area.Top+14,224,84);
        Box(g,right,Color.FromArgb(120,150,255));
        using(Brush text=new SolidBrush(Color.FromArgb(200,168,194,210)))
        using(Brush strong=new SolidBrush(Color.FromArgb(230,225,238,248))) {
            g.DrawString("世界地图",titleFont,strong,right.X+12,right.Y+7);
            g.DrawString("种子点 "+seeded+"   已加载 "+loaded,bodyFont,text,right.X+12,right.Y+27);
            g.DrawString("兴趣点 "+pois+" / "+engine.MapPois.Length+"   群系 "+engine.MapRegions.Length,bodyFont,text,right.X+12,right.Y+44);
            g.DrawString("缩放 "+zoom.ToString("0.0")+"x    "+FormatMeters(world.X/100)+" .. "+FormatMeters((world.X+world.Width)/100),smallFont,text,right.X+12,right.Y+64);
        }
        double barMeters=PickStep(scale,70,170);
        float barWidth=(float)(barMeters*100*scale);
        float bx=area.Left+18,by=area.Bottom-26;
        using(Pen bar=new Pen(Color.FromArgb(210,205,225,238),1.6f))
        using(Brush text=new SolidBrush(Color.FromArgb(215,205,225,238))) {
            g.DrawLine(bar,bx,by,bx+barWidth,by);
            g.DrawLine(bar,bx,by-5,bx,by+5);g.DrawLine(bar,bx+barWidth,by-5,bx+barWidth,by+5);
            string label=barMeters>=1000?(barMeters/1000).ToString("0.#")+" km":barMeters.ToString("0")+" m";
            g.DrawString(label,smallFont,text,bx,by-19);
        }
        using(Brush hint=new SolidBrush(Color.FromArgb(135,150,172,188)))
            g.DrawString("拖动平移 · 滚轮缩放 · 双击居中玩家",smallFont,hint,area.Left+18,area.Bottom-15);
    }

    void DrawLegendStrip(Graphics g){
        string[] poiCategories=PoiCategories;
        string[] poiNames=PoiNames;
        string[] resourceCategories={"metal","mineral","plant","tech","organic","other"};
        string[] resourceNames={"金属","矿物","植物","科技","生物材料","其他"};
        poiLegendHits.Clear();
        RectangleF strip=new RectangleF(12,Height-12-LegendHeight,Math.Max(10,Width-24),LegendHeight);
        using(Brush background=new SolidBrush(Color.FromArgb(238,5,11,17)))g.FillRectangle(background,strip);
        using(Pen border=new Pen(Color.FromArgb(70,90,160,190)))g.DrawRectangle(border,strip.X,strip.Y,strip.Width,strip.Height);
        using(Brush caption=new SolidBrush(Color.FromArgb(170,120,170,195)))
        using(Brush text=new SolidBrush(Color.FromArgb(220,205,220,232)))
        using(Brush dimText=new SolidBrush(Color.FromArgb(95,150,172,188))) {
            float y1=strip.Top+4,y2=strip.Top+30;
            g.DrawString("POI",smallFont,caption,strip.Left+6,y1+3);
            float poiStart=strip.Left+34;
            float poiCell=(strip.Right-8-poiStart)/poiCategories.Length;
            for(int i=0;i<poiCategories.Length;i++) {
                float x=poiStart+i*poiCell;
                bool visible=!hiddenPoiCategories.Contains(poiCategories[i]);
                poiLegendHits[poiCategories[i]]=new RectangleF(x-2,strip.Top+1,poiCell,25);
                PointF[] diamond={new PointF(x+3,y1+3),new PointF(x+6.2f,y1+6.5f),new PointF(x+3,y1+10),new PointF(x-0.2f,y1+6.5f)};
                if(visible) {
                    using(Brush dot=new SolidBrush(PoiColor(poiCategories[i])))g.FillPolygon(dot,diamond);
                } else {
                    using(Pen dot=new Pen(Color.FromArgb(130,PoiColor(poiCategories[i])),1f))g.DrawPolygon(dot,diamond);
                }
                g.DrawString(poiNames[i],smallFont,visible?text:dimText,x+10,y1);
            }
            g.DrawString("资源",smallFont,caption,strip.Left+6,y2+3);
            float resStart=strip.Left+34;
            float resCell=(strip.Right-8-resStart)/resourceCategories.Length;
            for(int i=0;i<resourceCategories.Length;i++) {
                float x=resStart+i*resCell;
                using(Brush dot=new SolidBrush(Color.FromArgb(225,LegendColor(resourceCategories[i]))))g.FillRectangle(dot,x,y2+4,8,8);
                g.DrawString(resourceNames[i],smallFont,text,x+12,y2);
            }
        }
    }

    static void Box(Graphics g,RectangleF rect,Color accent){
        using(Brush background=new SolidBrush(Color.FromArgb(205,7,14,20)))g.FillRectangle(background,rect);
        using(Brush line=new SolidBrush(accent))g.FillRectangle(line,rect.X,rect.Y,3,rect.Height);
    }

    void DrawHover(Graphics g,RectangleF area){
        SizeF size=g.MeasureString(hoverText,bodyFont);
        float x=Math.Min(hoverAt.X+14,area.Right-size.Width-14);
        float y=Math.Min(hoverAt.Y+14,area.Bottom-size.Height-14);
        RectangleF box=new RectangleF(x,y,size.Width+14,size.Height+8);
        using(Brush background=new SolidBrush(Color.FromArgb(220,6,13,19)))g.FillRectangle(background,box);
        using(Pen border=new Pen(Color.FromArgb(110,90,200,235)))g.DrawRectangle(border,box.X,box.Y,box.Width,box.Height);
        using(Brush text=new SolidBrush(Color.FromArgb(240,230,242,248)))g.DrawString(hoverText,bodyFont,text,x+7,y+4);
    }

    void Track(){
        Frame frame=engine.Latest;if(frame==null||!frame.Player.Valid)return;
        if(trail.Count==0){trail.Add(frame.Player);lastTrail=DateTime.UtcNow;return;}
        V3 last=trail[trail.Count-1];
        if((frame.Player-last).Length<150)return;
        if((DateTime.UtcNow-lastTrail).TotalMilliseconds<400)return;
        trail.Add(frame.Player);lastTrail=DateTime.UtcNow;
        if(trail.Count>240)trail.RemoveAt(0);
    }

    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left)return;
        string legend=PoiLegendCategoryAt(e.Location);
        if(legend!=null){TogglePoiCategory(legend);return;}
        if(followPlayer){
            Frame frame=engine.Latest;
            if(frame!=null&&frame.Player.Valid){
                panX=(float)frame.Player.X-(world.X+world.Width/2);
                panY=(float)frame.Player.Y-(world.Y+world.Height/2);
            }
            followPlayer=false;
        }
        dragging=true;dragStart=e.Location;dragPanX=panX;dragPanY=panY;Focus();
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        RectangleF area=MapArea();UpdateWorld(false);
        float scale=FitScale(area)*zoom;if(scale<=0)return;
        if(dragging){
            panX=dragPanX-(e.X-dragStart.X)/scale;
            panY=dragPanY+(e.Y-dragStart.Y)/scale;
            Invalidate();return;
        }
        Frame frame=engine.Latest;Settings settings=getSettings();
        float cx,cy;Center(area,out cx,out cy);
        if(showPois&&engine.MapPois!=null) {
            float bestPoi=11f;Poi foundPoi=null;PointF atPoi=PointF.Empty;
            foreach(Poi poi in engine.MapPois) {
                if(hiddenPoiCategories.Contains(poi.Category))continue;
                PointF p=Project(new V3(poi.X,poi.Y,poi.Z),area,scale,cx,cy);
                float dx=p.X-e.X,dy=p.Y-e.Y,dist=dx*dx+dy*dy;
                if(dist<bestPoi*bestPoi){bestPoi=(float)Math.Sqrt(dist);foundPoi=poi;atPoi=p;}
            }
            if(foundPoi!=null) {
                string distance="";
                if(frame!=null&&frame.Player.Valid) {
                    double dx=foundPoi.X-frame.Player.X,dy=foundPoi.Y-frame.Player.Y;
                    distance="   "+(Math.Sqrt(dx*dx+dy*dy)/100.0).ToString("0")+" m";
                }
                string poiText=foundPoi.Name+"   "+PoiLabel(foundPoi.Category)+distance;
                if(poiText!=hoverText||atPoi!=hoverAt){hoverText=poiText;hoverAt=atPoi;Invalidate();}
                return;
            }
        }
        if(frame==null||frame.Resources==null||settings==null){ClearHover();return;}
        float best=12f;Resource found=null;PointF at=PointF.Empty;
        foreach(Resource resource in frame.Resources){
            PointF p=Project(resource.Position,area,scale,cx,cy);
            float dx=p.X-e.X,dy=p.Y-e.Y,dist=dx*dx+dy*dy;
            if(dist<best*best){best=(float)Math.Sqrt(dist);found=resource;at=p;}
        }
        if(found==null){ClearHover();return;}
        string text=Catalog.ItemLabel(found.ClassName)+"   "+found.Distance.ToString("0")+" m";
        if(text!=hoverText||at!=hoverAt){hoverText=text;hoverAt=at;Invalidate();}
    }
    void ClearHover(){if(hoverText.Length>0){hoverText="";Invalidate();}}
    protected override void OnMouseUp(MouseEventArgs e){dragging=false;base.OnMouseUp(e);}
    protected override void OnMouseClick(MouseEventArgs e){
        base.OnMouseClick(e);
        if(e.Button!=MouseButtons.Right)return;
        RectangleF area=MapArea();UpdateWorld(false);
        float scale=FitScale(area)*zoom;if(scale<=0)return;
        float cx,cy;Center(area,out cx,out cy);
        Frame frame=engine.Latest;
        // right-click on teammate marker => teleport to teammate
        foreach(Teammate mate in frame==null?new Teammate[0]:(frame.Teammates??new Teammate[0])) {
            RectangleF hit;
            if(teammateHitsByPawn.TryGetValue(mate.Pawn,out hit)&&hit.Contains(e.Location)) {
                try {
                    string result=engine.TeleportTo(mate);
                    MessageBox.Show(this,result,"传送",MessageBoxButtons.OK,MessageBoxIcon.Information);
                } catch(Exception te){MessageBox.Show(this,"传送失败："+te.Message,"传送",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                return;
            }
        }
        // otherwise teleport to clicked map position (player Z preserved)
        double wx=cx+(e.X-area.Left-area.Width/2)/scale;
        double wy=cy-(e.Y-area.Top-area.Height/2)/scale;
        double z=frame!=null&&frame.Player.Valid?frame.Player.Z:0;
        try {
            string result=engine.TeleportTo(new V3(wx,wy,z));
            MessageBox.Show(this,result,"传送",MessageBoxButtons.OK,MessageBoxIcon.Information);
        } catch(Exception te){MessageBox.Show(this,"传送失败："+te.Message,"传送",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        base.OnMouseWheel(e);
        RectangleF area=MapArea();UpdateWorld(false);
        float oldScale=FitScale(area)*zoom;if(oldScale<=0)return;
        float cx,cy;Center(area,out cx,out cy);
        double wx=cx+(e.X-area.Left-area.Width/2)/oldScale;
        double wy=cy-(e.Y-area.Top-area.Height/2)/oldScale;
        zoom=ClampZoom(zoom*(e.Delta>0?1.25f:0.8f));
        float newScale=FitScale(area)*zoom;
        float newCx=(float)(wx-(e.X-area.Left-area.Width/2)/newScale);
        float newCy=(float)(wy+(e.Y-area.Top-area.Height/2)/newScale);
        followPlayer=false;
        panX=newCx-(world.X+world.Width/2);panY=newCy-(world.Y+world.Height/2);
        Invalidate();
    }
    protected override void OnDoubleClick(EventArgs e){base.OnDoubleClick(e);CenterPlayer();}
    protected override void Dispose(bool disposing){
        if(disposing){timer.Dispose();titleFont.Dispose();bodyFont.Dispose();smallFont.Dispose();}
        base.Dispose(disposing);
    }
}
}
