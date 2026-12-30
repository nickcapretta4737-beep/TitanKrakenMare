using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Collections.Generic;
namespace KrakenMare;

// Same layout, text, navigation, ink and animation code. GDI uses Arial as
// a stand-in for the Unity default. Optional argument writes preview PNGs.
internal static partial class FieldBook
{
    private static bool paint=true;
    private static Graphics g;
    private static Bitmap paper;
    private static readonly HashSet<string> problems=new();
    private static readonly Dictionary<(int,bool),Font> fonts=new();
    private static Color Shade(int rgb,float alpha=1)=>Color.FromArgb((int)(alpha*255),(rgb>>16)&255,(rgb>>8)&255,rgb&255);
    private static void Box(float x,float y,float w,float h,int rgb,float alpha=1)
    {
        if(!paint)return;
        using var brush=new SolidBrush(Shade(rgb,alpha));
        g.FillRectangle(brush,x,y,w,h);
    }
    private static void RingOverlay(float x,float y,float r,int rgb,float alpha)
    {
        using var pen=new Pen(Shade(rgb,alpha),Math.Max(1,r*.035f));
        g.DrawEllipse(pen,x-r,y-r,r+r,r+r);
    }
    private static void Upload()
    {
        paper?.Dispose();
        paper=new Bitmap(W,H);
        var data=paper.LockBits(new Rectangle(0,0,W,H),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
        byte[] swap=new byte[rgba.Length];
        for(int y=0;y<H;y++) for(int x=0;x<W;x++)
        {
            int s=((H-1-y)*W+x)*4,d=(y*W+x)*4;
            swap[d]=rgba[s+2];swap[d+1]=rgba[s+1];swap[d+2]=rgba[s];swap[d+3]=rgba[s+3];
        }
        Marshal.Copy(swap,0,data.Scan0,swap.Length);
        paper.UnlockBits(data);
    }
    private static void Picture(int x,int y)=>g.DrawImageUnscaled(paper,x,y);
    private static void Text(float x,float y,float w,float h,string s,int size,int rgb,bool bold=false,int alignment=0)
    {
        if(!paint)return;
        if(!fonts.TryGetValue((size,bold),out var font))
            fonts[(size,bold)]=font=new Font("Arial",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        using var format=new StringFormat(StringFormat.GenericTypographic);
        format.Alignment=alignment==1?StringAlignment.Center:alignment==2?StringAlignment.Far:StringAlignment.Near;
        format.LineAlignment=h<85?StringAlignment.Center:StringAlignment.Near;
        var z=g.MeasureString(s,font,(int)w-3,format);
        if(z.Height>h+.5f)problems.Add($"{current} | {z.Height:0} > {h} | {s}");
        using var brush=new SolidBrush(Shade(rgb));
        g.DrawString(s,font,brush,new RectangleF(x,y,w,h),format);
    }
    private static void Check(bool b,string s){if(!b)throw new Exception(s);}
    public static void Main(string[] args)
    {
        Prepare();
        Check(pages.Length==Tabs.Length*PerTab+1,"tab count");
        Check(pages.Length==Enum.GetValues<Plate>().Length,"plate count");
        using var bmp=new Bitmap(Width,Height);
        using var gallery=new Bitmap(4*300,6*198);
        using var grid=Graphics.FromImage(gallery);
        grid.Clear(Shade(Night));
        using var canvas=Graphics.FromImage(bmp); g=canvas;
        canvas.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        canvas.SmoothingMode=SmoothingMode.AntiAlias;
        var art=new HashSet<int>();
        if(args.Length>0)Directory.CreateDirectory(args[0]);
        for(int i=0;i<pages.Length;i++)
        {
            paint=true;target=i;Reset();
            var p=pages[i];
            Check((int)p.Drawing==i,"topic order "+i);
            Check(i==0 || p.Steps.Length==6,"bad step count "+i);
            g.Clear(Shade(0x081F27));
            Render(-1,-1,false,2.7f);
            var hash=new HashCode();hash.AddBytes(rgba);Check(art.Add(hash.ToHashCode()),"duplicate "+i);
            var tile=new Rectangle(300*(i%4)+4,198*(i/4)+4,292,185);
            grid.DrawImage(bmp,tile,new Rectangle(66,247,W,H),GraphicsUnit.Pixel);
            if(args.Length>0)bmp.Save(System.IO.Path.Combine(args[0],$"{i:00}-{p.Drawing}.png"));
            paint=false;
            Render(198,380,true,3.0f);Check(paused,"pause");
            Render(198,380,true,3.3f);Check(!paused,"play");
            Render(915,656,true,4);Check(target==(i+1)%pages.Length,"next "+i);
            Render(-1,-1,false,4.15f);Render(-1,-1,false,4.5f);
            Check(current==target,"transition "+i);
            if(i+1<pages.Length){Render(185,656,true,5);Check(target==i,"previous");}
        }
        for(int i=0;i<Tabs.Length;i++)
        {
            target=0; Reset();Render(620,174+61*i,true,10);Check(target==1+i*PerTab,"chapter "+i);
            Reset();Render(436,655,true,11);Check(target==0,"contents");
            Reset();Render(1136,121+i*81,true,12);Check(target==1+i*PerTab,"tab "+i);
        }
        Check(Render(1140,56,true,15),"close");
        if(args.Length>0)gallery.Save(System.IO.Path.Combine(args[0],"Plates.png"));
        if(args.Length>1 && args[1]=="--frames"){
            target=0;Reset();paint=true;
            int index=0;
            foreach(int page in new[]{0,5,13,19,0}){
                float start=index/12f;
                int frames=index>0 && page==0?6:36;
                Turn(page,start);
                for(int f=0;f<frames;f++){
                    g.Clear(Shade(0x081F27));
                    Render(-1,-1,false,index/12f);
                    bmp.Save(System.IO.Path.Combine(args[0],$"frame{index++:000}.png"));
                }
            }
        }
        paper.Dispose();
        foreach(var f in fonts.Values)f.Dispose();
        foreach(string s in problems)Console.WriteLine(s);
        Check(problems.Count==0,"Potential text overflow");
        Console.WriteLine($"Field guide passed {pages.Length} spreads, unique plates, navigation, pause and text layout.");
    }
}
