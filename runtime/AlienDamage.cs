using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using Objects.Structures;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienDirector
{
    // Fraction of maximum durability per bullet. Native damage and break
    // handlers own leaks, atmospheric release, destruction and replication.
    private static float ImpactFraction(Thing target) => target switch {
        GasCanister => .50f,
        DynamicGasCanister => .25f,
        Tank or InLineTank or StructureInLineTank => .125f,
        Cable or GlassSheet => .50f,
        WallTransparent => .34f,
        SolarPanel or Pipe => .25f,
        Frame => .025f,
        Wall => .05f,
        Door => .08f,
        Structure => .10f,
        PortableAtmospherics => .20f,
        Item => .34f,
        _ => .15f
    };

    private static void DamageGear(Human player,Thing gear,float fraction)
    {
        if(!gear || gear.IsBeingDestroyed || gear.IsBroken || gear.Indestructable ||
           gear.DamageState is not {Indestructable:false,Defend:false,MaxDamage:>0f} integrity ||
           !float.IsFinite(integrity.MaxDamage))return;
        float amount=integrity.MaxDamage*fraction*ExpeditionGear.WearMultiplier(gear);
        // Like Stationeers' collision path, puncture the pressure seal as
        // well as applying physical damage. The native setter syncs the leak.
        if(gear is AtmosphericItem air && (gear is ISuit || gear is GasMask)){
            float rate=player.Suit?.SuitVelocityLeakRatio ?? .005f;
            if(float.IsFinite(rate) && rate>0 && air.LeakRatio<1f){
                air.LeakReferences??=player.LeakReferences ?? new();
                air.LeakRatio=Mathf.Clamp01(air.LeakRatio+amount*rate);
            }
        }
        integrity.Damage(ChangeDamageType.Increment,amount,DamageUpdateType.Brute);
    }

    private static void DamageTarget(Thing target,Human shooter,Vector3 contact,float multiplier)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || !target || target==shooter ||
           target.IsCursor || target.IsBeingDestroyed || target.Indestructable ||
           target.GridController!=GridController.World ||
           target.DamageState is not {Indestructable:false,Defend:false,MaxDamage:>0f} damage ||
           !float.IsFinite(damage.MaxDamage) || damage.Total>=damage.MaxDamage)return;

        if(target is Entity entity){
            if(entity.IsDead)return;
            float hit=AlienRules.ShotDamage;
            if(entity is Human human){
                if(human.Invulnerability>0f)return;
                var suit=human.SuitSlot?.Get();
                var helmet=human.HelmetSlot?.Get();
                bool head=human.HeadBone && (contact-human.HeadBone.position).sqrMagnitude<=.32f*.32f;
                float protection=ExpeditionGear.ImpactMultiplier(human,head);
                if(suit && !suit.IsBroken && !suit.IsBeingDestroyed){
                    if(suit is IBodyArmor)hit=10f;
                    else if(suit is ISuit)hit=18f;
                    if(!head)DamageGear(human,suit,.10f*multiplier);
                }
                if(head && helmet is GasMask or HelmetBase)DamageGear(human,helmet,.10f*multiplier);
                hit*=protection;
            }
            damage.Damage(ChangeDamageType.Increment,hit*multiplier,DamageUpdateType.Brute);
            return;
        }

        if(target.IsBroken)return;
        if(target is DynamicThing item && item.ParentSlot is { } slot &&
           !(item is PortableAtmospherics && slot.Parent is IPortablesConnector port && port.TankSlot==slot))return;
        damage.Damage(ChangeDamageType.Increment,damage.MaxDamage*ImpactFraction(target)*multiplier,DamageUpdateType.Brute);
    }
}
