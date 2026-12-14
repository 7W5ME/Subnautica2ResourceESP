using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Collections.Generic;

namespace SN2ESP {
internal sealed class Painter:IDisposable {
    readonly Dictionary<string,Image> images=new Dictionary<string,Image>();
    readonly Dictionary<string,Bitmap> sprites=new Dictionary<string,Bitmap>();
    Font font;int fontSize;
    readonly Font hudFont=new Font("Microsoft YaHei UI",9,FontStyle.Regular);
    readonly Font hudSmall=new Font("Microsoft YaHei UI",8,FontStyle.Regular);
    readonly StringFormat centered=new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Near };
    internal int Visible,Eligible;
    internal Image LoadIcon(string path) {
        if(string.IsNullOrEmpty(path))return null;
        // Only imported copies underneath the workspace icon folder are loaded.
        string root=Path.GetFullPath(Files.PathOf("icons"))+Path.DirectorySeparatorChar;
        string full=Path.GetFullPath(Path.Combine(Files.Dir,path));
        if(!full.StartsWith(root,StringComparison.OrdinalIgnoreCase))return null;
        Image im;if(images.TryGetValue(full,out im))return im;
        try {using(Image source=Image.FromFile(full)){ im=new Bitmap(source); } images[full]=im;return im;}catch{return null;}
    }
    internal void Draw(Graphics g,int width,int height,Frame frame,Settings s,bool status) {
        g.SmoothingMode=SmoothingMode.AntiAlias;g.CompositingQuality=CompositingQuality.HighSpeed;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.InterpolationMode=InterpolationMode.NearestNeighbor;
        Visible=0;Eligible=0;
        if(font==null||fontSize!=s.FontSize){if(font!=null)font.Dispose();fontSize=s.FontSize;font=new Font("Microsoft YaHei UI",fontSize,FontStyle.Regular,GraphicsUnit.Pixel);}
        bool fresh=frame.Camera!=null&&(DateTime.UtcNow-frame.Time).TotalSeconds<1.5;
        if(s.Enabled && fresh) {
            List<RectangleF> occupied=new List<RectangleF>();HashSet<string> positions=new HashSet<string>();
            HashSet<string> hidden=new HashSet<string>(s.HiddenClasses,StringComparer.OrdinalIgnoreCase);
            foreach(Resource a in frame.Resources) {
                if(!Catalog.Allowed(a,s))continue;
                Rule rule=a.Category=="tech"&&Catalog.IsTechSite(a.ClassName)?Catalog.SiteRule(s):Catalog.MatchingRule(a,s);
                int limit=rule!=null&&rule.Distance>0?Math.Min(s.MaxDistance,rule.Distance):s.MaxDistance;
                if(a.Distance>limit||a.Distance<0.2)continue;
                Eligible++;
                PointF p;double depth;if(!frame.Camera.Project(a.Position,width,height,out p,out depth))continue;
                if(p.X<10||p.X>width-10||p.Y<20||p.Y>height-20)continue;
                string name=rule!=null&&rule.Label.Length>0?rule.Label:Catalog.ItemLabel(a.ClassName);
                string positionKey=name+":"+Math.Round(a.Position.X/25)+":"+Math.Round(a.Position.Y/25)+":"+Math.Round(a.Position.Z/25);
                if(!positions.Add(positionKey))continue;
                string shape=rule!=null&&rule.Shape!="跟随全局"?rule.Shape:s.Shape;
                Color color=rule==null?Catalog.ColorFor(a.Category):Files.ParseColor(rule.Color,Catalog.ColorFor(a.Category));
                color=Color.FromArgb(s.Opacity*255/100,color);
                float size=shape=="图标"?Math.Max(16,s.MarkerSize*1.6f):s.MarkerSize;
                RectangleF box=new RectangleF(p.X-size/2-2,p.Y-size/2-2,size+4,size+4);
                if(s.AvoidOverlap&&occupied.Any(b=>b.IntersectsWith(box)))continue;
                occupied.Add(box);
                DrawMarkerCached(g,p,shape,size,color,a.Category,rule==null?null:LoadIcon(rule.Icon));
                if(s.Labels||s.Distances) {
                    string text=(s.Labels?name:"")+(s.Labels&&s.Distances?"  ":"")+(s.Distances?a.Distance.ToString("0")+"m":"");
                    SizeF ts=g.MeasureString(text,font);float tx=p.X,ty=p.Y+size/2+3;
                    RectangleF label=new RectangleF(tx-ts.Width/2-3,ty-1,ts.Width+6,ts.Height+2);
                    if(!s.AvoidOverlap||!occupied.Any(b=>b.IntersectsWith(label))) {
                        using(Brush bg=new SolidBrush(Color.FromArgb(155,10,18,24)))g.FillRectangle(bg,label);
                        using(Brush fg=new SolidBrush(Color.FromArgb(s.Opacity*255/100,238,246,250)))g.DrawString(text,font,fg,new PointF(tx,ty),centered);
                        occupied.Add(label);
                    }
                }
                Visible++;if(Visible>=s.MaxMarkers)break;
            }
        }
        if(status && s.ShowStatus) {
            string text="物资 ESP  "+(s.Enabled?"ON":"OFF")+"   "+Visible+" / "+Eligible+"   "+s.Shape+"   "+s.MaxDistance+"m   ·   Ins / F6 菜单  /  F10 开关";
            if(!fresh)text="物资 ESP   "+frame.Status+"   ·   Insert 菜单";
            string coords=frame.Player.Valid?"X "+(frame.Player.X/100).ToString("0.0")+" m    Y "+(frame.Player.Y/100).ToString("0.0")+" m    Z "+(frame.Player.Z/100).ToString("0.0")+" m"+(frame.Camera==null?"":"    ·    朝向 "+frame.Camera.Yaw.ToString("0.0")+"°"):"";
            SizeF size=g.MeasureString(text,hudFont);SizeF size2=coords.Length>0?g.MeasureString(coords,hudSmall):SizeF.Empty;
            float boxWidth=Math.Max(size.Width,size2.Width)+24;float boxHeight=coords.Length>0?54:32;
            RectangleF bounds=new RectangleF(22,20,boxWidth,boxHeight);
            using(Brush bg=new SolidBrush(Color.FromArgb(195,12,24,31)))g.FillRectangle(bg,bounds);
            using(Brush line=new SolidBrush(s.Enabled?Color.FromArgb(96,222,218):Color.FromArgb(170,180,190)))g.FillRectangle(line,22,20,3,boxHeight);
            using(Brush fg=new SolidBrush(Color.FromArgb(225,238,244)))g.DrawString(text,hudFont,fg,34,27);
            if(coords.Length>0){using(Brush coord=new SolidBrush(Color.FromArgb(190,108,205,238)))g.DrawString(coords,hudSmall,coord,34,45);}
        }
    }
    internal static void DrawMarker(Graphics g,PointF p,string shape,float size,Color color,string category,Image icon) {
        float x=p.X,y=p.Y,r=size/2;
        using(Pen outline=new Pen(Color.FromArgb(220,7,15,22),3.5f))
        using(Pen pen=new Pen(color,1.8f))
        using(Brush brush=new SolidBrush(color))
        using(Brush fill=new SolidBrush(Color.FromArgb(Math.Min(110,(int)color.A),color))) {
            if(shape=="点") {
                r=Math.Max(2.5f,size*0.26f);g.DrawEllipse(outline,x-r,y-r,r*2,r*2);g.FillEllipse(brush,x-r,y-r,r*2,r*2);return;
            }
            if(shape=="菱形") {
                PointF[] diamond={new PointF(x,y-r),new PointF(x+r,y),new PointF(x,y+r),new PointF(x-r,y)};
                g.DrawPolygon(outline,diamond);g.FillPolygon(fill,diamond);g.DrawPolygon(pen,diamond);g.FillEllipse(brush,x-1.2f,y-1.2f,2.4f,2.4f);return;
            }
            if(icon!=null){g.DrawImage(icon,new RectangleF(x-r,y-r,size,size));return;}
            using(Brush background=new SolidBrush(Color.FromArgb(195,9,21,30)))g.FillEllipse(background,x-r-3,y-r-3,size+6,size+6);
            if(category=="metal") {
                PointF[] ingot={new PointF(x-r,y+r*.45f),new PointF(x-r*.55f,y-r*.65f),new PointF(x+r*.6f,y-r*.65f),new PointF(x+r,y+r*.45f),new PointF(x+r*.5f,y+r*.8f),new PointF(x-r*.6f,y+r*.8f)};
                g.FillPolygon(fill,ingot);g.DrawPolygon(pen,ingot);g.DrawLine(pen,x-r,y+r*.45f,x+r,y+r*.45f);g.DrawLine(pen,x+r*.6f,y-r*.65f,x+r*.2f,y+r*.45f);
            } else if(category=="mineral") {
                PointF[] crystal={new PointF(x,y-r),new PointF(x+r*.72f,y-r*.35f),new PointF(x+r*.48f,y+r*.7f),new PointF(x,y+r),new PointF(x-r*.65f,y+r*.4f),new PointF(x-r*.65f,y-r*.4f)};
                g.FillPolygon(fill,crystal);g.DrawPolygon(pen,crystal);g.DrawLine(pen,x,y-r,x,y+r);g.DrawLine(pen,x-r*.65f,y-r*.4f,x,y);g.DrawLine(pen,x+r*.72f,y-r*.35f,x,y);
            } else if(category=="plant") {
                g.FillEllipse(fill,x-r*.7f,y-r,size*0.75f,size);g.DrawEllipse(pen,x-r*.7f,y-r,size*.75f,size);g.DrawLine(pen,x-r*.4f,y+r,x+r*.45f,y-r*.65f);g.DrawLine(pen,x,y+r*.15f,x-r*.5f,y-r*.2f);
            } else if(category=="tech") {
                g.FillRectangle(fill,x-r*.6f,y-r*.6f,size*.6f,size*.6f);g.DrawRectangle(pen,x-r*.6f,y-r*.6f,size*.6f,size*.6f);
                for(int i=-1;i<=1;i++){float o=i*r*.4f;g.DrawLine(pen,x+o,y-r,x+o,y-r*.6f);g.DrawLine(pen,x+o,y+r*.6f,x+o,y+r);g.DrawLine(pen,x-r,y+o,x-r*.6f,y+o);g.DrawLine(pen,x+r*.6f,y+o,x+r,y+o);}
            } else if(category=="organic") {
                g.FillEllipse(fill,x-r*.65f,y-r,size*.65f,size);g.DrawEllipse(pen,x-r*.65f,y-r,size*.65f,size);g.DrawArc(pen,x-r*.4f,y-r*.2f,r*.8f,r*.9f,190,150);
            } else {g.DrawEllipse(pen,x-r*.75f,y-r*.75f,size*.75f,size*.75f);g.DrawLine(pen,x-r*.5f,y,x+r*.5f,y);g.DrawLine(pen,x,y-r*.5f,x,y+r*.5f);}
        }
    }
    void DrawMarkerCached(Graphics g,PointF p,string shape,float size,Color color,string category,Image icon) {
        if(icon!=null){float r=size/2;g.DrawImage(icon,new RectangleF(p.X-r,p.Y-r,size,size));return;}
        string key=shape+"|"+(int)size+"|"+color.ToArgb()+"|"+category;
        Bitmap sprite;
        if(!sprites.TryGetValue(key,out sprite)){
            int pad=(int)Math.Ceiling(size)+16;
            sprite=new Bitmap(pad*2,pad*2,PixelFormat.Format32bppPArgb);
            using(Graphics sg=Graphics.FromImage(sprite)){
                sg.SmoothingMode=SmoothingMode.AntiAlias;
                DrawMarker(sg,new PointF(pad,pad),shape,size,color,category,null);
            }
            if(sprites.Count>256){foreach(Bitmap b in sprites.Values)b.Dispose();sprites.Clear();}
            sprites[key]=sprite;
        }
        g.DrawImage(sprite,p.X-sprite.Width/2f,p.Y-sprite.Height/2f);
    }
    public void Dispose() {if(font!=null)font.Dispose();hudFont.Dispose();hudSmall.Dispose();centered.Dispose();foreach(Image i in images.Values)i.Dispose();images.Clear();foreach(Bitmap b in sprites.Values)b.Dispose();sprites.Clear();}
}
internal sealed class Overlay:Form {
    IntPtr dc,dib,old;Bitmap bitmap;Graphics graphics;Size canvas;
    internal int PaintMs,BlitMs;
    string lastSignature;
    internal readonly Painter Painter=new Painter();
    internal Overlay() {FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;Text="Subnautica 2 · 物资标记";}
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override CreateParams CreateParams {get {CreateParams c=base.CreateParams;c.ExStyle|=0x80000|0x20|0x80|0x08000000;return c;}}
    protected override void OnPaintBackground(PaintEventArgs e){}
    void ReleaseCanvas() {
        if(graphics!=null){graphics.Dispose();graphics=null;}if(bitmap!=null){bitmap.Dispose();bitmap=null;}
        if(dc!=IntPtr.Zero){Native.SelectObject(dc,old);Native.DeleteObject(dib);Native.DeleteDC(dc);dc=IntPtr.Zero;}
    }
    void EnsureCanvas(Size size) {
        if(size==canvas&&dc!=IntPtr.Zero)return;ReleaseCanvas();canvas=size;
        dc=Native.CreateCompatibleDC(IntPtr.Zero);
        Native.BITMAPINFO info=new Native.BITMAPINFO{Size=40,Width=size.Width,Height=-size.Height,Planes=1,BitCount=32};IntPtr bits;
        dib=Native.CreateDIBSection(dc,ref info,0,out bits,IntPtr.Zero,0);
        if(dib==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
        old=Native.SelectObject(dc,dib);bitmap=new Bitmap(size.Width,size.Height,size.Width*4,PixelFormat.Format32bppPArgb,bits);graphics=Graphics.FromImage(bitmap);
    }
    internal void Render(Rectangle bounds,Frame frame,Settings s,Rectangle menuBounds) {
        if(bounds.Width<100||bounds.Height<100){Hide();return;}
        string signature=bounds.Width+":"+bounds.Height+":"+(long)(frame.Camera.Position.X*2)+":"+(long)(frame.Camera.Position.Y*2)+":"+(long)(frame.Camera.Position.Z*2)+":"+(long)(frame.Camera.Yaw*10)+":"+(long)(frame.Player.X*2)+":"+(long)(frame.Player.Y*2)+":"+(long)(frame.Player.Z*2)
            +":"+s.Enabled+":"+s.Shape+":"+s.MaxDistance+":"+s.MarkerSize+":"+s.FontSize+":"+s.Opacity+":"+s.Labels+":"+s.Distances+":"+s.MaxMarkers+":"+s.AvoidOverlap+":"+s.Ores+":"+s.Plants+":"+s.Tech+":"+s.Organic+":"+s.Other+":"+s.Rules.Count+":"+s.HiddenClasses.Count+":"+menuBounds
            +":"+frame.Resources.Length+":"+frame.FilteredGathered+":"+frame.FilteredHidden+":"+frame.FilteredOpened+":"+frame.FilteredEmpty+":"+frame.FilteredUsed+":"+frame.FilteredUnlocked;
        if(signature==lastSignature)return;
        lastSignature=signature;
        EnsureCanvas(bounds.Size);System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        graphics.ResetClip();graphics.Clear(Color.Transparent);
        if(!menuBounds.IsEmpty){menuBounds.Offset(-bounds.X,-bounds.Y);graphics.ExcludeClip(menuBounds);}
        Painter.Draw(graphics,bounds.Width,bounds.Height,frame,s,true);
        PaintMs=(int)clock.ElapsedMilliseconds;clock.Restart();
        Native.POINT pt=new Native.POINT(bounds.X,bounds.Y),src=new Native.POINT(0,0);Native.SIZE size=new Native.SIZE(bounds.Width,bounds.Height);
        Native.BLENDFUNCTION blend=new Native.BLENDFUNCTION{Operation=0,Flags=0,Alpha=255,Format=1};
        if(!Visible)Show();Native.UpdateLayeredWindow(Handle,IntPtr.Zero,ref pt,ref size,dc,ref src,0,ref blend,2);
        BlitMs=(int)clock.ElapsedMilliseconds;
    }
    protected override void Dispose(bool disposing) {if(disposing){ReleaseCanvas();Painter.Dispose();}base.Dispose(disposing);}
}
}
