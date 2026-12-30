using System;

namespace KrakenMare;

// All measurements are in printed spread coordinates. Input and art use the
// same transform at every window size, including pillarboxed displays.
internal static partial class FieldBook
{
    private const int Width=1194, Height=728, Paper=0xFAF4E4, Ink=0x183840, Soft=0x476467,
        Sea=0x086863, Rust=0xA93D24, Gold=0xF4BC65, Mint=0x89D5C4, Rule=0xD3C9B2;
    private const float Duration=.32f;
    private static Leaf[] pages;
    private static string[] headings;
    private static int current, target, painted=-1;
    private static float turned=-1, still, offset;
    private static bool paused;
    private static float mx,my;
    private static bool tapped;

    private static void Prepare()
    {
        if(pages!=null)return;
        pages=Pages();
        headings=new string[pages.Length];
        headings[0]="CREW EDITION     /     TITAN";
        for(int i=1;i<pages.Length;i++)
            headings[i]=Chapters[(i-1)/PerTab].ToUpperInvariant()+"     /     "+((i-1)%PerTab+1)+" OF "+PerTab;
    }

    internal static void Reset()
    {
        current=target; turned=-1; paused=false; offset=0; tapped=false;
    }

    private static void Turn(int page,float now)
    {
        if(page<0 || page>=pages.Length || page==target)return;
        current=target; target=page; turned=now;
        paused=false; offset=0;
    }

    private static bool Over(float x,float y,float w,float h)=>mx>=x && mx<x+w && my>=y && my<y+h;
    private static bool Pick(float x,float y,float w,float h)=>tapped && Over(x,y,w,h);

    private static bool Render(float x,float y,bool click,float now)
    {
        Prepare();
        mx=x; my=y; tapped=click;
        float step=turned<0 ? 1f : Math.Max(0, Math.Min(1,(now-turned)/Duration));
        if(step>=1){current=target;turned=-1;}
        int n=step<.5f ? current : target;
        Leaf leaf=pages[n];
        int tab=(n-1)/PerTab;
        if(n==0)tab=-1;
        Cover(tab,now);
        // Running heads, bookplate and folios stay in the same place when
        // turning a page. No diagram generation on a pointer or keyboard event.
        Box(66,51,20,20,Sea);
        Box(70,55,4,12,Paper); Box(77,55,5,5,Gold); Box(77,63,5,4,Paper);
        Text(96,49,405,24,"B L A C K W A T E R     /     FIELD GUIDE",14,Sea,true);
        Text(600,49,444,24,headings[n],14,Sea,true,2);
        Box(66,82,456,1,Rule); Box(600,82,456,1,Rule);
        Text(66,94,456,54,leaf.Title,36,Ink,true);
        Text(67,154,455,88,leaf.Intro,19,Soft);
        const int px=66,py=247;
        if(Pick(px,py,456,308))
        {
            if(paused)offset=still-now;
            else still=now+offset;
            paused=!paused;
        }
        if(paint)
        {
            if(painted!=n)
            {
                DrawPlate(leaf.Drawing);
                Upload();
                painted=n;
            }
            Picture(px,py);
            Animate(leaf.Drawing,px,py,paused ? still : now+offset);
        }
        Box(px,py+290,456,2,Ink);
        Text(66,548,456,30,leaf.Legend,14,Ink,true);
        bool hover=Over(px,py,456,308);
        Box(66,588,9,9,paused ? Rust : Sea);
        Text(84,581,438,28,paused ? "Diagram paused   /   Click to play" :
            hover ? "Click the diagram to pause" : "Animated plate   /   Click to pause",15,Soft);
        if(n==0)Contents(now);
        else Checklist(leaf);
        Box(66,625,456,1,Rule); Box(600,625,456,1,Rule);
        Text(66,644,44,36,leaf.Folio,16,Rust,true);
        Text(1012,644,44,36,leaf.Facing,16,Rust,true,2);
        if(n==0)Text(115,645,402,35,"Arrow keys or wheel to turn pages",16,Soft);
        else
        {
            Link(114,642,132,"<   Previous",n-1,now);
            Link(389,642,133,"Contents",0,now);
        }
        Text(600,645,232,34,"Esc to close",16,Soft);
        if(n<pages.Length-1)Link(841,642,160,n==0 ? "Begin    >" : "Next    >",n+1,now,true);
        else Link(841,642,160,"Contents",0,now,true);
        if(paint && step<1)Fold(step,target>current);
        return Pick(1097,28,77,47);
    }

    private static void Cover(int tab,float now)
    {
        Box(17,26,1095,697,0, .45f);
        Box(9,11,1102,699,0x102F36);
        Box(13,15,1094,691,0x275358);
        Box(18,20,1084,681,0x153D42);
        for(int i=0;i<Tabs.Length;i++)
        {
            int y=97+i*81;
            bool over=Over(1081,y,103,66);
            Box(1070,y+4,116,66,0,.37f);
            Box(1070,y,114,66,i==tab ? Gold : over ? 0x397876 : 0x214C51);
            Box(1175,y+7,3,52,i==tab ? Rust : Mint);
            Text(1084,y,89,66,Tabs[i],16,i==tab ? Ink : Paper,true,1);
            if(over && tapped)Turn(1+i*PerTab,now);
        }
        Box(1097,30,77,44,Over(1097,28,77,47)?0xD2583A:Rust);
        Text(1097,30,77,44,"Close",16,Paper,true,1);
        for(int i=3;i>0;i--)
        {
            Box(32-i*2,30+i*3,1058+i*4,658,0xAC997B);
            Box(32-i*2,29+i*3,1058+i*4,657,0xE7DAC1);
        }
        Box(32,29,529,657,0xF6EFDC);
        Box(561,29,529,657,Paper);
        // Rounded gutter with graduated shadow and visible binding thread.
        for(int i=1;i<=7;i++)Box(561-4*i,29,i*8,657,0x573921,.042f);
        Box(559,29,4,657,0x745C43,.49f);
        for(int i=0;i<9;i++)Box(560,46+75*i,2,26,0xF5E2BD,.77f);
    }

    private static void Contents(float now)
    {
        Text(600,93,456,50,"Contents",31,Ink,true);
        for(int i=0;i<Tabs.Length;i++)
        {
            int top=151+61*i;
            int start=1+i*PerTab;
            if(Over(595,top,468,60))Box(595,top,468,60,0xE6E6CF);
            Text(600,top+4,405,26,Chapters[i],19,Sea,true);
            Text(600,top+30,410,26,Topics[i],16,Soft);
            Text(1000,top+4,56,51,pages[start].Folio,18,Rust,true,2);
            Box(600,top+60,456,1,Rule);
            if(Pick(595,top,468,60))Turn(start,now);
        }
        Text(600,583,456,32,pages[0].Note,16,Soft);
    }

    private static readonly string[] Numerals={"1","2","3"};
    private static void Checklist(Leaf p)
    {
        for(int i=0;i<3;i++)
        {
            int top=99+133*i;
            Box(600,top+4,29,29,Sea);
            Text(600,top+4,29,29,Numerals[i],17,Paper,true,1);
            Text(642,top,414,34,p.Steps[i*2],21,Ink,true);
            Text(642,top+36,414,93,p.Steps[i*2+1],18,Ink);
        }
        Box(600,503,456,108,0xF2E3C9);
        Box(600,503,5,108,Rust);
        Text(620,512,421,91,p.Note,17,0x663720);
    }

    private static void Link(int x,int y,int w,string s,int page,float now,bool filled=false)
    {
        bool over=Over(x,y,w,40);
        Box(x,y,w,40,filled ? over ? 0x0B8382 : Sea : over ? 0xD4DAC2 : 0xE7E4CF);
        Text(x,y,w,40,s,17,filled ? Paper : Sea,true,1);
        if(tapped && over)Turn(page,now);
    }

    private static void Fold(float t,bool forward)
    {
        float d=.5f-.5f*(float)Math.Cos(t*Math.PI);
        float x=32+1058*(forward?1-d:d);
        float angle=(float)Math.Sin(Math.PI*t);
        // A moving shadow followed by the curled edge of the leaf.
        for(int i=1;i<=6;i++)Box(x-i*14*angle,29,i*28*angle,657,0x5E4424,.055f*angle);
        for(int j=0;j<7;j++)
        {
            float u=(forward ? j-5 : 4-j)*7*angle;
            Box(x+u,29,7*angle,657,j<=3?Paper:0xF2E0C0,.92f*angle);
        }
    }
}
