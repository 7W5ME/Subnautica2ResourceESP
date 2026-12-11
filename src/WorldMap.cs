using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace SN2ESP {
internal sealed class WorldMap:Control {
    static readonly double[] Steps={5,10,20,50,100,200,500,1000,2000,5000,10000,20000,50000};
    readonly Engine engine;
    readonly Func<Settings> getSettings;
    readonly Timer timer=new Timer();
    readonly List<V3> trail=new List<V3>();
    readonly Font titleFont,bodyFont,smallFont;
    float zoom=1f,panX,panY;
    bool followPlayer=true,showSeeded=true,showLoaded=true;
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

    internal void FitWorld(){zoom=1f;panX=panY=0;followPlayer=false;Invalidate();}
    internal void CenterPlayer(){followPlayer=true;panX=panY=0;if(zoom<4f)zoom=4f;Invalidate();}
    internal void ZoomIn(){zoom=ClampZoom(zoom*1.3f);Invalidate();}
    internal void ZoomOut(){zoom=ClampZoom(zoom/1.3f);Invalidate();}
    static float ClampZoom(float v){return Math.Max(0.5f,Math.Min(24f,v));}

    RectangleF MapArea(){return new RectangleF(12,12,Math.Max(10,Width-24),Math.Max(10,Height-24));}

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
        int seeded=0,loaded=0;
        if(showSeeded)seeded=DrawSeeded(g,area,scale,cx,cy,settings);
        if(showLoaded)loaded=DrawLoaded(g,area,scale,cx,cy,settings);
        DrawTrail(g,area,scale,cx,cy);
        DrawPlayer(g,area,scale,cx,cy);
        g.Restore(state);
        DrawHud(g,area,scale,cx,cy,settings,seeded,loaded);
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

    void DrawHud(Graphics g,RectangleF area,float scale,float cx,float cy,Settings settings,int seeded,int loaded){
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
        RectangleF right=new RectangleF(area.Right-238,area.Top+14,224,64);
        Box(g,right,Color.FromArgb(120,150,255));
        using(Brush text=new SolidBrush(Color.FromArgb(200,168,194,210)))
        using(Brush strong=new SolidBrush(Color.FromArgb(230,225,238,248))) {
            g.DrawString("世界地图",titleFont,strong,right.X+12,right.Y+7);
            g.DrawString("种子点 "+seeded+"   已加载 "+loaded,bodyFont,text,right.X+12,right.Y+27);
            g.DrawString("缩放 "+zoom.ToString("0.0")+"x    "+FormatMeters(world.X/100)+" .. "+FormatMeters((world.X+world.Width)/100),smallFont,text,right.X+12,right.Y+44);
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
        string[] categories={"metal","mineral","plant","tech","organic","other"};
        string[] names={"金属","矿物","植物","科技","生物材料","其他"};
        float ly=area.Bottom-14-categories.Length*17;
        using(Brush text=new SolidBrush(Color.FromArgb(185,175,198,214))) {
            for(int i=0;i<categories.Length;i++){
                using(Brush dot=new SolidBrush(Color.FromArgb(225,LegendColor(categories[i]))))g.FillRectangle(dot,area.Right-112,ly,9,9);
                g.DrawString(names[i],smallFont,text,area.Right-98,ly-3);
                ly+=17;
            }
        }
        using(Brush hint=new SolidBrush(Color.FromArgb(135,150,172,188)))
            g.DrawString("拖动平移 · 滚轮缩放 · 双击居中玩家",smallFont,hint,area.Left+18,area.Bottom-15);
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
        if(frame==null||frame.Resources==null||settings==null){ClearHover();return;}
        float cx,cy;Center(area,out cx,out cy);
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
