using UnityEngine;
using static KrakenMare.Coating;

namespace KrakenMare;

internal sealed partial class WeaponShape
{
    // The pistol has a tall ceramic nose. The carbine has a long ventilated
    // jacket, an underside brace, an aperture sight and a retractable stock.
    // Only a short return sleeve moves. The busbars and muzzle stay fixed.
    private void Induction(bool carbine)
    {
        var b=Body;var a=Motion;var battery=Feed;
        int tip=carbine?-405:-243;
        var shell=carbine?Slate:Oxide;
        b.Profile(Rubber,0,55,6,(-145,-20),(-125,32),(117,37),(144,21),(124,-33),(95,-41),(-115,-40));
        b.Profile(shell,0,59,6,(-139,-12),(-123,33),(-95,49),(95,49),(123,28),(113,-7),(-85,-17));
        b.Block(Oxide,-28,46,0,216,10,36,3);
        Controls(b,28);
        b.Block(Rubber,126,18,0,30,37,50,4);
        b.Block(Steel,140,18,0,6,30,38,2);
        b.Block(Rubber,144,18,0,3,21,32,1);
        b.Block(Diode,146,18,0,1,3,17);
        b.Stamp(-15,-24,27.95f,carbine?12:6,Steel);
        b.Block(Oxide,-91,-41,0,85,31,68,6);
        b.Block(Steel,-91,-56,0,78,9,65,3);
        battery.Turn(Rubber,new(-91,-50,0),new(-91,-144,0),30,30);
        battery.Turn(Steel,new(-91,-130,0),new(-91,-144,0),32,31,12);
        battery.Turn(Oxide,new(-91,-141,0),new(-91,-152,0),30,28,12);
        battery.Turn(Copper,new(-91,-72,0),new(-91,-80,0),31,31);
        // Recessed status light in a protected inspection slot on the cell.
        foreach(int s in Both){
            battery.Block(Oxide,-91,-102,29*s,35,50,8,3);
            battery.Block(Rubber,-91,-102,33*s,16,34,2,1);
            battery.Block(Diode,-91,-98,34*s,3,19,1);
            for(int i=0;i<3;i++)battery.Block(Steel,-91,-113+i*11,34*s,17,2,2);
            b.Block(Rubber,-87,-43,s*34,31,14,5,2);
            b.Block(Amber,-87,-43,s*37,18,4,2);

            b.Profile(Rubber,s*29,4,1,(-111,15),(-93,37),(21,37),(6,12));
            for(int i=0;i<7;i++)
                b.Block(Steel,-87+13*i,24,s*31,5,21,4,1,-9);
            b.Profile(shell,s*30,7,2,(9,3),(36,39),(94,39),(111,20),(99,1));
            b.Pin(90,27,s*34,4);b.Pin(33,11,s*34);
            b.Block(Rubber,64,17,s*34,30,10,2,.5f);
            for(int i=0;i<3;i++)b.Block(i==2?Amber:Diode,55+8*i,17,s*35,4,5,1,0,-1);
            // Insulated feed from the cell latch to the forward emitter.
            b.Turn(Oxide,new(-107,-43,s*28),new(-155,-10,s*29),7,7,12);
            b.Turn(Copper,new(-112,-40,s*28),new(-121,-33.5f,s*28),8,8,12);
        }
        b.Axle(Oxide,-100,tip+23,12,25,24);
        int collar=tip+56;
        a.Axle(Steel,collar+15,collar-9,12,31,32,22,16);
        a.Axle(Copper,collar+7,collar+1,12,32,32,28);
        b.Axle(Rubber,collar-10,tip+12,12,33,29,16,12);
        b.Axle(Steel,tip+18,tip,12,24,23,13,12);
        b.Axle(Glass,tip+18,tip+11,12,14);
        b.Axle(Diode,tip+10,tip+9,12,9,9,6);
        for(int j=0;j<4;j++){
            float y=j==0?1:j==2?-1:0,z=j==1?1:j==3?-1:0;
            b.Turn(Oxide,new(tip+41,12+28*y,z*28),new(tip+3,12+24*y,z*24),6,5,8);
        }
        if(!carbine){
            b.Profile(Oxide,0,66,7,(-176,-6),(-175,34),(-151,52),(-116,51),(-111,-14),(-159,-22));
            b.Block(Rubber,-144,50,0,46,8,28,2);
            foreach(int s in Both){
                b.Pin(-145,24,33*s,5);
                for(int i=0;i<3;i++)b.Block(Copper,-157+i*9,2,33*s,4,13,2,0,-4);
            }
            Iron(b,97,-146,53);
            return;
        }
        Stock(Oxide,true);
        b.Profile(Slate,0,45,5,(145,31),(207,28),(214,-7),(183,-15),(148,-12));
        foreach(int s in Both){
            b.Block(Oxide,181,11,23*s,49,11,4,1,-3);
            b.Pin(162,11,25*s,3);
            b.Pin(198,11,25*s,3);
            b.Block(Steel,202,-48,17*s,20,10,9,2,-10);
        }
        b.Profile(Oxide,0,36,4,(171,-10),(221,-2),(228,-67),(195,-52));
        Rail(b,-309,109,52);
        Aperture(b,41,-292,92);
        b.Block(Oxide,-232,39,0,195,24,49,4);
        b.Block(Rubber,-239,-26,0,183,31,52,6);
        b.Block(Oxide,-317,10,0,16,78,70,6);
        b.Block(Oxide,-157,11,0,24,80,69,5);
        for(int i=0;i<10;i++)b.Block(Oxide,-287+i*11,-37,0,5,13,54,2,-4);
        foreach(int s in Both){
            // Copper bus behind the slats, protected by the two load-bearing
            // shoulders. Pale, narrow witness line at the top of the jacket.
            b.Block(Copper,-238,9,s*24,148,32,5,1);
            b.Block(Diode,-238,19,s*27,134,2,1);
            b.Profile(Slate,s*31,12,3,(-326,28),(-311,49),(-144,49),(-134,28));
            b.Profile(Oxide,s*31,12,3,(-317,-26),(-319,-6),(-146,-6),(-158,-26));
            for(int i=0;i<8;i++)b.Block(Oxide,-302+i*18,10,s*30,10,39,10,1.6f,-15);
            b.Pin(-308,39,s*37,4);b.Pin(-162,39,s*37,4);
            b.Pin(-297,-15,s*37);b.Pin(-175,-15,s*37);
            for(int i=0;i<3;i++)b.Block(Amber,-277+8*i,39,s*37,4,9,1,0,-4);
        }
    }
}
