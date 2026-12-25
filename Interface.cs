using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Text;

partial class Flow {
    static readonly Color Paper=Color.FromArgb(255,251,242),Brown=Color.FromArgb(42,22,13),
        Orange=Color.FromArgb(255,94,13),Leaf=Color.FromArgb(22,100,63),Mid=Color.FromArgb(111,93,78),
        Rule=Color.FromArgb(229,218,203),Peach=Color.FromArgb(255,217,175);
    static void Fill(Graphics g,Color c,float x,float y,float w,float h,float r){
        using(var b=new SolidBrush(c))using(var p=Round(x,y,w,h,r))g.FillPath(b,p);
    }
    static void Letter(Graphics g,string s,float x,float y,float size,Color c,string font="Segoe UI",FontStyle style=FontStyle.Regular,bool center=false){
        using(var f=new Font(font,size,style,GraphicsUnit.Pixel))
        using(var b=new SolidBrush(c))
        using(var format=new StringFormat(StringFormat.GenericTypographic){LineAlignment=StringAlignment.Center,Alignment=center?StringAlignment.Center:StringAlignment.Near,FormatFlags=StringFormatFlags.NoWrap})
            g.DrawString(s,f,b,new PointF(x,y),format);
    }
    static void Mark(Graphics g,float x,float y,float d){
        var save=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(d/100,d/100);
        using(var b=new SolidBrush(Orange))g.FillEllipse(b,0,0,100,100);
        using(var path=new GraphicsPath()){
            path.AddBezier(15,79,35,74,29,21,65,21);
            path.AddLine(65,21,86,21);
            path.AddBezier(86,21,77,43,59,27,54,46);
            path.AddLine(54,46,75,46);
            path.AddBezier(75,46,68,63,59,58,49,61);
            path.AddBezier(49,61,44,78,34,83,15,79);
            g.FillPath(Brushes.White,path);
        }
        g.Restore(save);
    }
    static void WavePrint(Graphics g){
        var save=g.Save();g.SetClip(new RectangleF(174,74,183,121),CombineMode.Intersect);
        for(int i=0;i<31;i++){
            float k=i/30f;
            using(var p=new Pen(Color.FromArgb(232,80+(int)(44*k),7),1.08f)){
                g.DrawBezier(p,168,208+k*20,240,204-k*107,257,86+k*168,305,114+k*25);
                g.DrawBezier(p,305,114+k*25,332,127-k*68,341,55+k*78,388,88+k*55);
            }
        }
        g.Restore(save);
    }
    static void Key(Graphics g,string name,float x,float w){
        Fill(g,Color.FromArgb(212,155,102),x,142,w,29,6);
        Fill(g,Paper,x,141,w,28,6);
        Letter(g,name,x+w/2,155,13,Brown,"Segoe UI Semibold",FontStyle.Regular,true);
    }
    static void RowIcon(Graphics g,int i,int y){
        var save=g.Save();g.TranslateTransform(29,y-9);
        using(var p=new Pen(i==6?Mid:Brown,1.5f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
            if(i==0){
                using(var path=Round(6,6,11,11,2))g.DrawPath(p,path);
                g.DrawLines(p,new Point[]{new Point(3,12),new Point(1,12),new Point(1,1),new Point(12,1),new Point(12,3)});
            }else if(i==1){
                for(int j=0;j<5;j++){int h=new[]{2,5,8,4,2}[j];g.DrawLine(p,1+j*4,9-h,1+j*4,9+h);}
            }else if(i==2){
                g.DrawLine(p,1,4,17,4);g.DrawLine(p,6,1,12,1);
                g.DrawLines(p,new Point[]{new Point(3,5),new Point(4,17),new Point(14,17),new Point(15,5)});
                g.DrawLine(p,7,8,7,13);g.DrawLine(p,11,8,11,13);
            }else if(i==3){
                g.DrawLines(p,new Point[]{new Point(1,13),new Point(12,2),new Point(16,6),new Point(5,17),new Point(1,17),new Point(1,13)});
                g.DrawLine(p,10,5,13,8);g.DrawLine(p,11,17,17,17);
            }else if(i==4){
                using(var path=Round(1,2,16,12,2))g.DrawPath(p,path);
                g.DrawLine(p,6,17,12,17);g.DrawLine(p,9,14,9,17);g.DrawLine(p,1,11,17,11);
            }else if(i==5){
                g.DrawLine(p,1,5,17,5);g.DrawLine(p,1,13,17,13);
                g.FillEllipse(Brushes.White,4,2,6,6);g.DrawEllipse(p,4,2,6,6);
                g.FillEllipse(Brushes.White,10,10,6,6);g.DrawEllipse(p,10,10,6,6);
            }else{g.DrawArc(p,2,2,14,14,-55,290);g.DrawLine(p,9,0,9,8);}
        }
        g.Restore(save);
    }
    static readonly string[] names={"Copy last dictation","Copy original transcript","Forget last dictation","Smart Cleanup","Start at sign-in","Cleanup models","Quit Flow"};
    static readonly int[] centers={233,275,317,375,417,459,517};
    static void DrawPanel(Graphics g,int hover,bool smart,bool login){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using(var paper=new SolidBrush(Paper))g.FillRectangle(paper,0,0,376,546);
        Mark(g,23,19,38);
        Letter(g,"Flow",68,36,35,Brown,"Arial",FontStyle.Bold);
        using(var b=new SolidBrush(Leaf))g.FillEllipse(b,257,34,7,7);
        Letter(g,"On device",271,37,13,Leaf,"Segoe UI Semibold");
        using(var clip=Round(19,74,338,121,13)){
            var save=g.Save();g.SetClip(clip);
            using(var b=new SolidBrush(Peach))g.FillRectangle(b,19,74,338,121);
            WavePrint(g);g.Restore(save);
        }
        Letter(g,"Hold to talk",37,111,31,Brown,"Georgia");
        Key(g,"Ctrl",39,45); Letter(g,"+",91,154,16,Brown); Key(g,"Space",110,62);
        using(var p=new Pen(Rule,1)){g.DrawLine(p,24,346,352,346);g.DrawLine(p,24,488,352,488);}
        for(int i=0;i<7;i++){
            int cy=centers[i];
            if(i==hover)Fill(g,Color.FromArgb(245,234,218),16,cy-20,344,40,8);
            RowIcon(g,i,cy);
            Letter(g,names[i],62,cy,14.5f,i==6?Mid:Brown,"Segoe UI Semibold");
            if(i==5){
                Letter(g,prefs.Mode.ToString(),287,cy,13,Leaf,"Segoe UI Semibold",FontStyle.Regular,true);
                using(var arrow=new Pen(Leaf,1.6f))g.DrawLines(arrow,new Point[]{new Point(339,cy-4),new Point(343,cy),new Point(339,cy+4)});
            }
            if(i==3||i==4){
                bool on=i==3?smart:login;
                Fill(g,on?Leaf:Color.FromArgb(190,179,165),310,cy-10,36,20,10);
                g.FillEllipse(Brushes.White,on?328:312,cy-8,16,16);
            }
        }
        Letter(g,"45 sec limit",270,517,13,Mid);
        using(var edge=new Pen(Rule,1))g.DrawRectangle(edge,0,0,375,545);
    }
    sealed class TrayPanel : Form {
        readonly Flow host;
        float zoom=1;
        int hover=-1;
        [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int val,int len);
        [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(Point p,uint flags);
        [DllImport("shcore.dll")]static extern int GetDpiForMonitor(IntPtr mon,int type,out uint x,out uint y);
        public TrayPanel(Flow app){
            host=app;Text="Flow";Icon=host.tray.Icon;AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;TopMost=true;DoubleBuffered=true;BackColor=Paper;
            Deactivate+=(o,e)=>Hide();
        }
        public void Open(){
            if(Visible){Hide();return;}
            var pt=Cursor.Position;var rect=Screen.FromPoint(pt).WorkingArea;
            uint dx,dy;GetDpiForMonitor(MonitorFromPoint(pt,2),0,out dx,out dy);
            zoom=Math.Min(Math.Max(1,dx/96f),Math.Min((rect.Width-24)/376f,(rect.Height-24)/546f));
            int w=(int)Math.Round(376*zoom),h=(int)Math.Round(546*zoom);
            var bounds=new Rectangle(Math.Max(rect.Left+10,Math.Min(rect.Right-w-10,pt.X-w/2)),
                Math.Max(rect.Top+10,Math.Min(rect.Bottom-h-10,pt.Y-h-8)),w,h);
            hover=-1;Bounds=bounds;Show();Bounds=bounds;
            int radius=2;DwmSetWindowAttribute(Handle,33,ref radius,4);
            SetForegroundWindow(Handle);Activate();Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){
            e.Graphics.ScaleTransform(zoom,zoom);DrawPanel(e.Graphics,hover,!File.Exists(disabled),File.Exists(startup));
        }
        int Hit(Point pos){
            if(pos.X<16*zoom||pos.X>360*zoom)return -1;
            for(int i=0;i<7;i++)if(Math.Abs(pos.Y/zoom-centers[i])<20)return i;
            return -1;
        }
        void Highlight(int i){if(hover==i)return;hover=i;Cursor=i<0?Cursors.Default:Cursors.Hand;Invalidate();}
        protected override void OnMouseMove(MouseEventArgs e){Highlight(Hit(e.Location));}
        protected override void OnMouseLeave(EventArgs e){Highlight(-1);}
        protected override void OnMouseClick(MouseEventArgs e){if(e.Button==MouseButtons.Left)Choose(Hit(e.Location));}
        protected override bool ProcessCmdKey(ref Message m,Keys k){
            if(k==Keys.Escape){Hide();return true;}
            if(k==Keys.Down||k==Keys.Tab){Highlight((hover+1)%7);return true;}
            if(k==Keys.Up||k==(Keys.Shift|Keys.Tab)){Highlight(hover<1?6:hover-1);return true;}
            if(k==Keys.Enter||k==Keys.Space){Choose(hover);return true;}
            return base.ProcessCmdKey(ref m,k);
        }
        protected override void OnFormClosing(FormClosingEventArgs e){
            if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}else base.OnFormClosing(e);
        }
        void Choose(int i){
            if(i<0)return;
            try{
                if(i<2){
                    string value=i==0?host.last:host.original;
                    Hide();if(value.Length==0)host.Tip("No dictation yet.");else Clipboard.SetText(value);
                }else if(i==2){host.last=host.original="";Hide();host.Tip("Last dictation cleared.");}
                else if(i==3){if(File.Exists(disabled))File.Delete(disabled);else File.WriteAllText(disabled,"off");}
                else if(i==4)Startup(!File.Exists(startup));
                else if(i==5){Hide();host.Configure(zoom);return;}
                else{Hide();Application.ExitThread();return;}
                Invalidate();
            }catch(Exception ex){host.Tip(ex.Message);}
        }
    }
    TrayPanel panel;
    static Bitmap Frame(Phase mode,double t,float energy,float zoom){
        var bmp=new Bitmap((int)Math.Round(240*zoom),(int)Math.Round(76*zoom),PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(bmp)){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(zoom,zoom);g.TranslateTransform(16,14);
            for(int i=11;i>0;i--)Fill(g,Color.FromArgb(12-i,53,26,6),-i,3-i,208+2*i,44+2*i,13+i);
            Fill(g,Brown,0,0,208,44,13);
            Mark(g,10,9,26);
            if(mode==Phase.Recording){
                for(int i=0;i<15;i++){
                    float h=(float)(2.6+Math.Sin(Math.PI*(i+1)/16)*(3+19*energy)*(.52+.28*Math.Sin(i*1.43-t*8)+.20*Math.Cos(i*.79+t*5)));
                    Fill(g,Color.FromArgb(255,140,61),47+i*4.2f,22-h/2,2.7f,h,1.29f);
                }
                Letter(g,"0:"+Math.Min(45,(int)t).ToString("00"),134,22,13.5f,t>=40?Peach:Paper,"Segoe UI Semibold",FontStyle.Regular,true);
                Fill(g,Color.FromArgb(82,55,40),160,11,36,22,5);
                Letter(g,"Esc",178,22,12,Paper,"Segoe UI Semibold",FontStyle.Regular,true);
            }else{
                Letter(g,mode.ToString(),49,21,17,Paper,"Georgia");
                for(int i=0;i<3;i++){
                    float h=4+(float)(5+5*Math.Sin(t*7-i*1.3));
                    Fill(g,i==1?Orange:Peach,171+i*7,22-h/2,3.5f,h,1.7f);
                }
            }
        }
        return bmp;
    }
    static void ExportIcon(){
        int[] sizes={16,20,24,32,40,48,64,128,256};
        using(var writer=new BinaryWriter(File.Create("Flow.ico"))){
            writer.Write((short)0);writer.Write((short)1);writer.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            var images=new System.Collections.Generic.List<byte[]>();
            foreach(int n in sizes){
                using(var img=new Bitmap(n,n))
                using(var g=Graphics.FromImage(img))
                using(var ms=new MemoryStream()){
                    g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                    Mark(g,0,0,n);img.Save(ms,ImageFormat.Png);images.Add(ms.ToArray());
                    writer.Write((byte)n);writer.Write((byte)n);writer.Write((short)0);writer.Write((short)1);
                    writer.Write((short)32);writer.Write((int)ms.Length);writer.Write(offset);offset+=(int)ms.Length;
                }
            }
            foreach(var bytes in images)writer.Write(bytes);
        }
        using(var img=new Bitmap(1024,1024))using(var g=Graphics.FromImage(img)){
            g.SmoothingMode=SmoothingMode.AntiAlias;Mark(g,0,0,1024);img.Save("Flow-logo.png",ImageFormat.Png);
        }
    }
    static void Preview(string path){
        using(var sheet=new Bitmap(1400,1204))
        using(var g=Graphics.FromImage(sheet)){
            g.Clear(Color.FromArgb(241,231,211));g.ScaleTransform(2,2);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var save=g.Save();g.TranslateTransform(29,28);
            for(int i=18;i>0;i--)Fill(g,Color.FromArgb(6-i/4,64,33,12),-i,6-i,376+2*i,546+2*i,12+i);
            using(var clip=Round(0,0,376,546,10)){g.SetClip(clip);DrawPanel(g,-1,true,true);}
            g.Restore(save);
            string[] labels={"RECORDING","TRANSCRIBING","POLISHING"};
            for(int i=0;i<3;i++){
                Letter(g,labels[i],450,122+i*126,11,Mid,"Segoe UI Semibold");
                using(var bar=Frame((Phase)i,8.1,.96f,2))g.DrawImage(bar,434,130+i*126,240,76);
            }
            sheet.Save(path,ImageFormat.Png);
        }
    }
}

