using System.Collections.Generic;
using UnityEngine;

namespace KrakenMare;

internal static partial class ExpeditionPlates
{
    // Split breastplate with a recessed sternum latch. Keep the central
    // upper and lower display openings in the original suit uncovered.
    private static Mesh SuitShell(Dictionary<string,int> bones=null,Matrix4x4[] poses=null)
    {
        var skin=new Skin(bones);
        bool packed=bones==null;
        Face Chest(float x,float y,float z,float pitch=0,float yaw=0,float roll=0)=>
            new(x,y-(packed?602:0),z+(packed?25:0),pitch,yaw,roll);
        skin.Joint("spine_03");
        for(int s=-1;s<=1;s+=2){
            var chest=Chest(s*74,674,149,11,s*27,s*9);
            skin.Plate(chest,119,99,42,17,Tone.Carbon,15,Tone.Graphite);
            var shield=chest.Offset(0,3,7);
            skin.Plate(shield,110,85,10,14,Tone.Graphite,14,Tone.Rim);
            skin.Mark(shield,0,23,82,8,Tone.Orange);
            skin.Mark(shield,-s*14,11,54,3,Tone.Ceramic);
            skin.Mark(shield,s*31,11,12,3,Tone.Alloy);
            if(s==1){
                var plate=shield.Offset(-4,-12,4);
                skin.Plate(plate,54,24,6,5,Tone.Seal,0,Tone.Alloy);
                skin.Mark(plate,-10,0,23,6,Tone.Mint);
                skin.Mark(plate,7,0,4,6,Tone.Mint);
                skin.Mark(plate,16,0,4,6,Tone.Graphite);
            }else{
                for(int i=-1;i<=1;i++)skin.Mark(shield,i*16,-11,8,21,Tone.Seal,-21);
            }
            // Rear face stays within the existing backpack standoff.
            var rear=Chest(s*99,697,-146,5,s*154);
            skin.Plate(rear,76,144,29,15,Tone.Carbon,4);
            skin.Mark(rear,0,39,52,8,Tone.Orange);
            for(int i=0;i<4;i++)skin.Mark(rear,0,14-i*15,42,7,Tone.Seal);
        }
        var latch=Chest(0,665,173,9);
        skin.Plate(latch,36,62,21,8,Tone.Seal,1,Tone.Alloy);
        skin.Plate(latch.Offset(0,2,4),20,37,6,4,Tone.Alloy,0,Tone.Rim);
        skin.Mark(latch,0,-21,11,4,Tone.Orange);

        // Overlapping waist lames articulate separately when the spine bends.
        for(int k=0;k<3;k++){
            skin.Joint(k==0?"spine_02":k==1?"spine_01":"pelvis");
            var belt=Chest(0,562-k*49,158-k*5,-5);
            skin.Plate(belt,122-k*4,44,25,9,Tone.Carbon,9,Tone.Alloy);
            skin.Mark(belt,0,-6,70,5,Tone.Seal);
            for(int s=-1;s<=1;s+=2){
                skin.Mark(belt,38*s,7,12,4,k==2?Tone.Orange:Tone.Alloy);
                var flank=Chest(s*(83-k*2),564-k*49,132-k*4,-6,s*43,-s*8);
                skin.Plate(flank,77,42,26,7,Tone.Graphite,4);
            }
        }
        for(int s=-1;s<=1;s+=2){
            string side=s<0?"_l":"_r";
            skin.Joint("upperarm"+side);
            // A raised pauldron wraps from the shoulder cap to the upper
            // arm. The folded item has shorter shoulders and no hanging limbs.
            var pauldron=packed ? new Face(241*s,116,18,-24,76*s) : new Face(266*s,720,-6,-26,76*s);
            skin.Plate(pauldron,161,130,47,24,Tone.Carbon,8,Tone.Graphite);
            var cap=pauldron.Offset(0,7,9);
            skin.Plate(cap,150,108,14,22,Tone.Alloy,9,Tone.Rim);
            skin.Mark(cap,0,23,122,10,Tone.Orange);
            skin.Mark(cap,0,11,121,4,Tone.Carbon);
            skin.Plate(cap.Offset(0,-13,4),69,33,6,8,Tone.Graphite,5,Tone.Carbon);
            for(int n=-1;n<=1;n++)skin.Mark(cap.Offset(0,-13,4),n*14,0,7,16,Tone.Ceramic,-25);
            var ridge=packed ? new Face(188*s,196,14,-60,81*s) : new Face(203*s,796,-12,-60,81*s);
            skin.Plate(ridge,129,84,32,14,Tone.Graphite,5,Tone.Rim);
            skin.Mark(ridge,0,3,86,11,Tone.Carbon);
            var front=packed ? new Face(196*s,115,99,-8,31*s,4*s) : new Face(204*s,709,84,-8,31*s,4*s);
            skin.Plate(front,78,115,28,17,Tone.Graphite,4);
            skin.Mark(front,0,25,48,9,Tone.Orange);
            skin.Mark(front,0,-19,26,7,Tone.Mint);
            if(packed)continue;
            var sleeve=new Face(284*s,627,-15,-21,81*s);
            skin.Plate(sleeve,102,48,30,10,Tone.Graphite,4);
            skin.Mark(sleeve,0,-8,77,6,Tone.Carbon);

            // Weight each hard piece to one joint. Leave elbow and wrist
            // folds clear for gun handling, reloads and tool animation.
            skin.Joint("lowerarm"+side);
            var arm=Face.Limb(new Vector3(321*s,504,15),Vector3.right*s,new Vector3(-57*s,138,-80));
            skin.Plate(arm,97,111,31,14,Tone.Carbon,6);
            var guard=arm.Offset(0,7,7);
            skin.Plate(guard,82,85,10,11,Tone.Graphite,5,Tone.Rim);
            skin.Mark(guard,0,24,63,8,Tone.Orange);
            for(int i=0;i<3;i++)skin.Mark(guard,0,5-i*12,45,6,Tone.Seal);
            skin.Mark(arm,0,-44,51,5,Tone.Ceramic);
            skin.Joint("thigh"+side);
            var thigh=new Face(174*s,371,39,-4,70*s);
            skin.Plate(thigh,117,102,30,12,Tone.Carbon,5);
            skin.Plate(thigh.Offset(0,5,6),103,77,10,10,Tone.Graphite,7);
            skin.Mark(thigh.Offset(0,5,6),0,16,75,6,Tone.Alloy);
            skin.Mark(thigh,0,-41,67,5,Tone.Orange);
            var thighFront=new Face(92*s,372,113,1,14*s);
            skin.Plate(thighFront,97,97,22,12,Tone.Graphite,6);
            skin.Mark(thighFront,0,24,62,5,Tone.Carbon);
            skin.Joint("calf"+side);
            var knee=new Face(s*95,259,145,-4,6*s);
            skin.Plate(knee,121,91,40,18,Tone.Carbon,6,Tone.Graphite);
            var pad=knee.Offset(0,1,6);
            skin.Plate(pad,106,76,11,14,Tone.Alloy,7,Tone.Rim);
            skin.Mark(pad,0,14,71,9,Tone.Orange);
            skin.Mark(pad,0,-10,40,7,Tone.Carbon);
            var shin=new Face(s*99,152,112,-3,8*s);
            skin.Plate(shin,103,104,32,15,Tone.Graphite,11);
            skin.Plate(shin.Offset(0,3,5),43,84,8,7,Tone.Carbon,4);
            skin.Mark(shin.Offset(0,3,5),0,19,23,5,Tone.Ceramic);
        }
        return skin.Build(packed?"Blackwater folded suit":"Blackwater articulated armour",poses);
    }

    private static Mesh HelmetShell()
    {
        var skin=new Skin();
        // The lamp sits above the central visor. Leave that section open
        // and frame the glass with two raked brows and a separate chin bar.
        for(int s=-1;s<=1;s+=2){
            var brow=new Face(87*s,39,154,-23,30*s,-8*s);
            skin.Plate(brow,105,39,32,7,Tone.Graphite,0,Tone.Rim);
            skin.Mark(brow,0,3,69,6,Tone.Orange);
            var crown=new Face(61*s,138,-43,-72,88*s);
            skin.Plate(crown,224,63,39,14,Tone.Graphite,0,Tone.Alloy);
            skin.Mark(crown,0,6,176,10,Tone.Carbon);
            skin.Mark(crown,-66*s,-11,35,5,Tone.Ceramic);
            var ear=new Face(179*s,-52,-43,-3,90*s);
            skin.Plate(ear,162,157,40,37,Tone.Carbon,9,Tone.Alloy);
            var ring=ear.Offset(0,0,9);
            skin.Plate(ring,121,121,14,33,Tone.Alloy,0,Tone.Rim);
            var relay=ring.Offset(0,0,5);
            skin.Plate(relay,94,94,8,26,Tone.Graphite,0,Tone.Carbon);
            skin.Mark(relay,0,22,60,7,Tone.Orange);
            skin.Mark(relay,0,4,42,6,Tone.Mint);
            for(int i=-1;i<=1;i++)skin.Mark(relay,14*i,-15,6,15,Tone.Seal,-22);
            var cheek=new Face(111*s,-167,104,12,42*s,14*s);
            skin.Plate(cheek,97,54,30,12,Tone.Graphite,6,Tone.Rim);
            for(int i=-1;i<=1;i++)skin.Mark(cheek,17*i,0,8,24,Tone.Seal,-23*s);
            var neck=new Face(103*s,-66,-211,3,151*s);
            skin.Plate(neck,91,142,30,15,Tone.Graphite,8);
            skin.Mark(neck,0,20,60,8,Tone.Orange);
            for(int i=0;i<3;i++)skin.Mark(neck,0,-2-i*14,47,6,Tone.Carbon);
        }
        var chin=new Face(0,-176,152,15);
        skin.Plate(chin,147,47,28,10,Tone.Carbon,12,Tone.Rim);
        skin.Plate(chin.Offset(0,0,5),75,32,8,6,Tone.Graphite,4);
        skin.Mark(chin.Offset(0,0,5),0,1,39,6,Tone.Mint);
        var nape=new Face(0,-58,-251,0,180);
        skin.Plate(nape,129,126,27,19,Tone.Carbon,6);
        skin.Mark(nape,0,17,79,8,Tone.Mint);
        skin.Mark(nape,0,-8,79,8,Tone.Graphite);
        skin.Mark(nape,0,-23,79,8,Tone.Graphite);
        return skin.Build("Blackwater helmet guards");
    }
}
