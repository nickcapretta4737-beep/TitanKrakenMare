using UnityEngine;

namespace KrakenMare;

internal static partial class ExpeditionPlates
{
    // Front elevations with a deliberately heavy silhouette. Keep the
    // orange recognition bands readable even on the small slot buttons.
    private static Sprite Icon(bool head)
    {
        const int size=112;
        var pixels=new Color32[size*size];
        Color32 black=new(5,6,8,255),carbon=new(16,18,21,255),steel=new(33,36,41,255),
            alloy=new(54,59,65,255),edge=new(124,132,140,255),white=new(187,194,199,255),
            orange=new(255,118,31,255),mint=new(89,255,213,255);
        void Paint(Color32 ink,int side,params int[] coords)
        {
            var points=new Vector2Int[coords.Length/2];
            for(int i=0;i<points.Length;i++)points[i]=new Vector2Int(56+side*coords[i*2],coords[i*2+1]);
            RodVisuals.FillIconFace(pixels,size,ink,points);
        }
        void Panel(Color32 ink,int x,int y,int w,int h,int cut=0)
        {
            if(cut==0)Paint(ink,1,x-w,y-h,x+w,y-h,x+w,y+h,x-w,y+h);
            else Paint(ink,1,x-w+cut,y-h,x+w-cut,y-h,x+w,y-h+cut,x+w,y+h-cut,
                x+w-cut,y+h,x-w+cut,y+h,x-w,y+h-cut,x-w,y-h+cut);
        }
        if(head){
            Panel(black,0,56,45,48,21);
            Panel(alloy,0,57,42,45,20);
            Panel(steel,0,55,40,42,19);
            Panel(black,0,50,39,27,13);
            Panel(new Color32(20,49,64,255),0,52,35,21,10);
            Paint(new Color32(30,83,99,255),1,-33,62,-21,72,24,72,-8,34,-22,34,-33,45);
            Paint(new Color32(68,151,160,255),1,-30,59,-19,69,3,69,-12,62);
            Paint(new Color32(131,215,207,255),1,-27,61,-17,69,-9,69,-19,64);
            for(int s=-1;s<=1;s+=2){
                Panel(black,43*s,52,10,19,5);
                Panel(s<0?alloy:steel,44*s,54,7,16,4);
                Panel(mint,45*s,52,3,5);
                Paint(edge,s,8,82,16,100,24,97,34,83);
                Paint(carbon,s,13,83,20,97,23,95,29,83);
                Paint(black,s,5,74,8,85,34,84,42,71,36,65);
                Paint(steel,s,6,77,10,84,32,83,39,72);
                Paint(orange,s,9,76,11,81,32,79,35,73);
                Paint(carbon,s,9,29,28,40,42,38,33,19,17,15);
                Paint(s<0?edge:alloy,s,11,28,29,38,39,36,31,22,17,18);
                for(int i=0;i<3;i++)Paint(black,s,16+i*5,25+i*2,19+i*5,32+i*2,22+i*5,32+i*2,19+i*5,25+i*2);
            }
            Panel(black,0,82,10,8,3);
            Panel(white,0,83,7,3);
            Panel(black,0,20,19,12,6);
            Panel(steel,0,21,16,9,5);
            Panel(mint,0,22,9,2);
        }else{
            Panel(black,0,52,32,46,10);
            Panel(edge,0,93,24,8,6);
            Panel(black,0,94,19,4,3);
            Panel(steel,0,86,22,4);
            for(int i=0;i<3;i++){
                int y=21+11*i;
                Panel(alloy,0,y,22+i,5,3);
                Panel(steel,0,y-1,20+i,4,2);
                Panel(carbon,0,y-2,13,1);
            }
            for(int s=-1;s<=1;s+=2){
                Panel(black,s*37,68,16,20,7);
                Panel(s<0?edge:alloy,s*38,72,14,16,6);
                Panel(steel,s*39,70,12,13,4);
                Panel(orange,s*40,76,10,3);
                Panel(mint,s*43,64,5,2);
                Panel(carbon,s*28,33,5,17,3);
                Paint(black,s,3,46,0,77,24,84,39,70,31,52);
                Paint(s<0?edge:alloy,s,5,48,2,74,23,81,36,70,29,54);
                Paint(s<0?alloy:steel,s,7,51,4,72,23,79,34,69,28,56);
                Paint(orange,s,6,68,6,73,26,78,31,73);
                Panel(carbon,s*18,61,8,4,1);
            }
            Panel(mint,-18,62,6,1);
            Panel(black,0,64,5,12,2);
            Panel(edge,0,65,2,6);
            Panel(orange,0,14,8,2);
        }
        return RodVisuals.CreateIcon(pixels,size,head?"Blackwater armoured helmet":"Blackwater armoured hardsuit");
    }
}
