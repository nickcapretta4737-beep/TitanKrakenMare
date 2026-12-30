using System;
using System.Collections.Generic;
using System.Globalization;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using UnityEngine;
using Offer=KrakenMare.TradeCatalog.Offer;

namespace KrakenMare;

internal static partial class MissionBoard
{
    private const string SearchField="KrakenMare.Store.Search";
    private const string UnitField="KrakenMare.Store.Units.";
    private const int RowHeight=40, ViewHeight=200;
    private static readonly List<Offer> listings=new(), lines=new();
    private static readonly HashSet<string> included=new(StringComparer.Ordinal);
    private static readonly List<(string Id,int Count)> confirmedLines=new();
    private static readonly Color stripe=new(.057f,.123f,.147f), muted=new(.53f,.66f,.69f);
    private static bool shopping,imports,review;
    private static string query="";
    private static Offer chosen,editing;
    private static string unfinished;
    private static Vector2 browse,reviewScroll;
    private static GUIStyle product,search,price,smallPrice,storeNote,storeDetail,balance,quantity;
    private static int catalogSize=-1;
    private static long confirmCard,confirmTotal;

    // Keep the buyer informed after leaving the terminal, including in Free
    // mode. Other crew can follow the shared flight from their computers.
    private static GUIStyle receiptStyle;
    private static string lastFlight;
    private static float nextFlight;
    private static void DeliveryBanner()
    {
        bool waiting=TitanStore.Waiting;
        if(waiting && (Time.unscaledTime>=nextFlight || StoreFlight.Current==null))
        {
            lastFlight=StoreFlight.Status;
            nextFlight=Time.unscaledTime+.25f;
        }
        string text=waiting ? lastFlight??TitanStore.Notice : TitanStore.Notice;
        if(string.IsNullOrEmpty(text))return;
        EnsureStyles();
        receiptStyle??=new GUIStyle(prompt){wordWrap=false,clipping=TextClipping.Clip,richText=false};
        float width=Mathf.Min(620,Screen.width*.84f);
        var panel=new Rect((Screen.width-width)*.5f,Screen.height*.25f,width,30f);
        var tint=GUI.color;
        try
        {
            Fill(panel,new Color(Ink.r,Ink.g,Ink.b,.91f));
            Fill(new Rect(panel.x,panel.y,4,panel.height),waiting?Mint:Gold);
            TrackerLine(new Rect(panel.x+8,panel.y,width-16,panel.height),text,receiptStyle,Paper);
        }
        finally { GUI.color=tint; }
    }

    private static void CloseStore()
    {
        // The cart and flight belong to TitanStore and survive closing the
        // computer. A confirmation belongs only to this open review screen.
        shopping=review=false;
        chosen=editing=null;
        DisarmOrder();
        browse=reviewScroll=default;
        query="";
        listings.Clear();
        lines.Clear();
        included.Clear();
        catalogSize=-1;
    }

    private static void DisarmOrder()
    {
        confirmCard=confirmTotal=0;
        confirmedLines.Clear();
    }

    private static void StoreStyles()
    {
        if(product!=null)return;
        product=new GUIStyle(copy){fontSize=15,alignment=TextAnchor.MiddleLeft,wordWrap=false,clipping=TextClipping.Clip};
        price=new GUIStyle(product){fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleRight};
        smallPrice=new GUIStyle(price){fontSize=13};
        balance=new GUIStyle(product){fontSize=22,fontStyle=FontStyle.Bold};
        storeNote=new GUIStyle(product){fontSize=14};
        storeDetail=new GUIStyle(storeNote){wordWrap=true};
        search=new GUIStyle(GUI.skin.textField){fontSize=16,alignment=TextAnchor.MiddleLeft,richText=false};
        quantity=new GUIStyle(search){fontSize=14,alignment=TextAnchor.MiddleCenter,padding=new RectOffset(2,2,1,1)};
    }

    private static void GroupCart()
    {
        // Group by the ID used on the wire. Trader variants with the same
        // display name can contain different quantities, alloys or gases.
        included.Clear();
        lines.Clear();
        var cart=TitanStore.Cart;
        for(int i=0;i<cart.Count;i++)
        {
            var offer=cart[i];
            if(included.Add(offer.Id))lines.Add(offer);
        }
        if(review && lines.Count==0)SwitchView(false);
        if(review && chosen!=null && !included.Contains(chosen.Id))chosen=null;
        if(editing!=null && (!included.Contains(editing.Id) || GUI.GetNameOfFocusedControl()!=UnitField+editing.Id))
            editing=null;
    }

    private static void SwitchView(bool showCart)
    {
        review=showCart;
        chosen=editing=null;
        reviewScroll=default;
        DisarmOrder();
        GUI.FocusControl(null);
    }

    private static void StorePanel()
    {
        StoreStyles();
        var player=InventoryManager.ParentHuman;
        var card=MissionLedger.PaymentCard(player);
        if(!TitanStore.ValidCard(card))card=null;
        bool waiting=TitanStore.Waiting;
        GroupCart();
        TrackerLine(new Rect(26,54,350,34),card?$"Balance   {Math.Floor(card.Currency):N0} cr":"No credit card",balance,Paper);
        TrackerLine(new Rect(383,55,350,34),review || waiting?"Keep the same card equipped until touchdown.":
            "Freight included    •    Pay at touchdown",price,Gold);

        if(review)
        {
            if(Key(new Rect(26,96,171,34),"Back to shop")){SwitchView(false);return;}
            Text(new Rect(215,96,371,34),waiting?"DELIVERY IN PROGRESS":"REVIEW DELIVERY",eyebrow,Mint);
            if(waiting)Text(new Rect(601,96,132,34),"Order locked",prompt,Gold);
            else if(Key(new Rect(601,96,132,34),"Clear cart"))
            {
                TitanStore.ClearCart();
                SwitchView(false);
                return;
            }
        }
        else CatalogTabs();

        var rows=review ? lines : listings;
        ref Vector2 offset=ref (review ? ref reviewScroll : ref browse);
        StoreKeyboard(rows,ref offset,waiting);
        StoreTable(rows,ref offset,waiting);

        int count=TitanStore.Cart.Count;
        long total=TitanStore.Total;
        string detail=editing!=null
            ? $"Enter a whole quantity from 1 to {TitanStore.Limit(editing):N0}. Use Remove to delete the line."
            : chosen!=null ? ProductDetail(chosen)
            : review?"Type an exact quantity or use + and −. Payment is taken only when the rocket lands.":
              imports?"Imported goods cost 20× the highest trader price, rounded up in 5 cr steps. Minimum 50 cr per lot.":
              "Guns ship empty. Order ammo separately. Both exotic weapons require an Arc Cell.";
        Text(new Rect(27,359,706,38),detail,storeDetail,editing!=null?Gold:Paper);

        Fill(new Rect(26,402,708,1),Slate);
        TrackerLine(new Rect(26,411,134,42),$"{count} / {TitanStore.MaxLots} SLOTS",eyebrow,count>=TitanStore.MaxLots?Gold:Mint);
        TrackerLine(new Rect(162,411,196,42),$"Total   {total:N0} cr",balance,Paper);
        var action=new Rect(366,410,368,44);
        bool busy=TitanStore.Busy;
        bool funds=card && card.Currency>=total;
        bool ready=review && editing==null && count>0 && total>0 && total<=CreditCard.MAX_CURRENCY && funds && !waiting && !busy;
        bool armed=ready && confirmCard!=0 && confirmCard==card.ReferenceId && confirmTotal==total &&
            Time.unscaledTime<confirmUntil && MatchesConfirmation();
        if(!armed)DisarmOrder();
        if(!review && count>0)
        {
            if(Key(action,waiting?"View order":"Review cart",true)){SwitchView(true);return;}
        }
        else if(ready)
        {
            if(Key(action,armed?$"Confirm delivery    /    {total:N0} cr":"Request delivery",true))
            {
                if(armed)
                {
                    TitanStore.Request(opened,card);
                    DisarmOrder();
                }
                else
                {
                    confirmCard=card.ReferenceId;
                    confirmTotal=total;
                    confirmUntil=Time.unscaledTime+8f;
                    foreach(var line in lines)confirmedLines.Add((line.Id,TitanStore.Units(line)));
                }
                return;
            }
        }
        else
        {
            Fill(action,Slate);
            Text(action,waiting?"Order pending":editing!=null?"Check the quantity":count==0?"Add items to your cart":busy?"Delivery rocket in use":
                total>CreditCard.MAX_CURRENCY?$"Exceeds card limit of {CreditCard.MAX_CURRENCY:N0} cr":
                !card?"Equip a credit card":$"Need {total-Math.Floor(card.Currency):N0} more cr",button,muted);
        }

        // Keep the current flight and the most recent receipt readable at
        // once, including the coordinates when a different crew member orders.
        string status=TitanStore.FlightStatus;
        string hint=!card ? player.IsArtificial?"Keep a credit card in your worn pack or hand.":
            "Keep a credit card in your uniform or hand." : review?
            "Each stack uses a cargo slot. Remove deletes the whole line.":
            "Ctrl+F to search    •    Up / Down to select    •    + / − to change quantity";
        string flight=status??(waiting?"Waiting for the pilot to confirm the landing site.":
            busy?"Delivery rocket in use":"Delivery rocket ready");
        TrackerLine(new Rect(26,462,708,26),flight,storeNote,Mint);
        string notice=TitanStore.Notice;
        TrackerLine(new Rect(26,490,708,29),notice??hint,storeNote,notice==null?muted:Gold);
    }

    private static bool MatchesConfirmation()
    {
        if(lines.Count!=confirmedLines.Count)return false;
        for(int i=0;i<lines.Count;i++)
            if(lines[i].Id!=confirmedLines[i].Id || TitanStore.Units(lines[i])!=confirmedLines[i].Count)return false;
        return true;
    }

    private static string Rate(Offer offer) => TitanStore.StackSize(offer)>1 && offer.Quantity!=1f
        ? $"{offer.Cost:N0} cr / {offer.Quantity:0.###}" : $"{offer.Cost:N0} cr each";

    private static string ProductDetail(Offer offer)
    {
        if(offer.PrefabName==TitanStore.DeepChip)return ChartSurvey.DeepUnlocked?
            "Installed for this crew. Press M and choose Deep ore.":
            "Installs at touchdown for the crew. Press M to see deep basins on explored ground.";
        if(offer.PrefabName==ExpeditionGear.Helmet)return "U cycles scanner lenses. Y highlights broken cables, pipes and damaged structures.";
        if(offer.PrefabName==AuroraUniform.Id)return "150% hygiene, cooling and a built-in toilet. Includes 12 L of water and an empty waste canister.";
        if(offer.PrefabName==Abyss.Sub)return "Wear in the back slot. Includes gas, spare oxygen, a battery, cargo and sonar.";
        if(offer.PrefabName is Blackout.SiloKit or Blackout.SensorKit)return "Story project. See Special / Blackout before ordering.";
        if(offer.PrefabName==AlienArms.ArcPistol)return "100 damage · 42 m · up to 3 targets. Requires an Arc Cell, sold separately.";
        if(offer.PrefabName==AlienArms.ArcCarbine)return "150 damage · 70 m · up to 5 targets. Requires an Arc Cell, sold separately.";
        if(offer==TitanStore.ArcCells)return $"Up to {AlienArms.ArcCellLimit} cells per slot. A full 180 kJ cell powers 300 Arc Pistol shots or 150 Storm Carbine shots.";
        if(offer.PrefabName==PickupSignal.Id)return "Throw within 100 m of the terminal. Request a ship during the 90 s smoke signal.";
        if(offer.PrefabName==MissionBoard.SurveyId)return "Charged battery included. Place on dry ground and press Start Scan. Hunters hear the signal.";
        int size=TitanStore.StackSize(offer);
        string units=size>1 ? $"{size:N0} per stack" : "1 per slot";
        return $"{offer.Name}    •    {Rate(offer)}    •    {units}    •    Max {TitanStore.Limit(offer):N0}";
    }

    private static void CatalogTabs()
    {
        bool changed=false;
        if(Key(new Rect(26,96,138,34),"Blackwater",!imports)) { imports=false; changed=true; }
        if(Key(new Rect(172,96,146,34),"Trader goods",imports)) { imports=true; changed=true; }
        if(changed){query="";GUI.FocusControl(null);}
        Text(new Rect(331,96,72,34),"SEARCH",eyebrow,Mint);
        GUI.SetNextControlName(SearchField);
        string filter=GUI.TextField(new Rect(401,96,290,34),query,48,search);
        if(Key(new Rect(699,96,35,34),"×")){filter="";GUI.FocusControl(SearchField);}
        IReadOnlyList<Offer> source=imports ? TradeCatalog.All : TitanStore.Specials;
        if(!changed && filter==query && catalogSize==source.Count)return;
        chosen=null;
        browse=default;
        query=filter;
        catalogSize=source.Count;
        listings.Clear();
        foreach(var offer in source)
            if(offer.Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0 ||
                offer.PrefabName.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)listings.Add(offer);
    }

    private static void StoreKeyboard(List<Offer> rows,ref Vector2 offset,bool waiting)
    {
        var e=UnityEngine.Event.current;
        if(e.type!=EventType.KeyDown)return;
        if(!review && (e.control || e.command) && e.keyCode==KeyCode.F)
        {
            GUI.FocusControl(SearchField);
            e.Use();
            return;
        }
        string focus=GUI.GetNameOfFocusedControl();
        if(focus!=null && focus.StartsWith(UnitField,StringComparison.Ordinal))
        {
            if(e.keyCode is KeyCode.Return or KeyCode.KeypadEnter)
            {
                if(editing==null)GUI.FocusControl(null);
                e.Use();
            }
            return;
        }
        if(focus==SearchField)
        {
            if(e.keyCode is not (KeyCode.Return or KeyCode.KeypadEnter or KeyCode.DownArrow))return;
            GUI.FocusControl(null);
            chosen=rows.Count>0?rows[0]:null;
            offset=default;
            e.Use();
            return;
        }
        if(rows.Count==0 || waiting)return;
        if(e.keyCode is KeyCode.UpArrow or KeyCode.DownArrow)
        {
            int i=rows.IndexOf(chosen);
            i=i<0 ? 0 : Mathf.Clamp(i+(e.keyCode==KeyCode.UpArrow?-1:1),0,rows.Count-1);
            chosen=rows[i];
            offset.y=Mathf.Clamp(offset.y,(i+1)*RowHeight-ViewHeight,i*RowHeight);
        }
        else if(chosen!=null && (e.keyCode is KeyCode.Equals or KeyCode.Plus or KeyCode.KeypadPlus) && rows.Contains(chosen))
            Adjust(chosen,1);
        else if(chosen!=null && (e.keyCode is KeyCode.Minus or KeyCode.KeypadMinus) && rows.Contains(chosen))
            Adjust(chosen,-1);
        else return;
        e.Use();
    }

    private static void Adjust(Offer offer,int delta)
    {
        DisarmOrder();
        GUI.FocusControl(null);
        editing=null;
        chosen=offer;
        int count=TitanStore.Units(offer),limit=TitanStore.Limit(offer);
        if(delta>0 && count>=limit)return;
        // A first click adds the advertised bundle. Further clicks add or
        // subtract one round, ingot or package at a time, even in a full hold.
        int target=count==0 && delta>0 ? TitanStore.InitialUnits(offer) : count+delta;
        TitanStore.SetUnits(offer,Mathf.Clamp(target,0,limit));
    }

    private static void UnitEditor(Offer offer,int count,int limit,Rect box)
    {
        // Empty or incomplete edits never delete merchandise. Only a valid
        // whole number changes the cart. Leaving the field cancels a draft.
        string shown=editing==offer?unfinished:count.ToString(CultureInfo.InvariantCulture);
        string name=UnitField+offer.Id;
        GUI.SetNextControlName(name);
        string entry=GUI.TextField(box,shown,10,quantity);
        if(GUI.GetNameOfFocusedControl()==name)chosen=offer;
        if(entry==shown)return;
        DisarmOrder();
        if(int.TryParse(entry,NumberStyles.None,CultureInfo.InvariantCulture,out int n) && n>0 && n<=limit)
        {
            editing=null;
            TitanStore.SetUnits(offer,n);
        }
        else
        {
            editing=offer;
            unfinished=entry;
        }
    }

    private static bool LotKey(Rect box,string value,bool enabled)
    {
        if(enabled)return Key(box,value);
        // Reserve the same control as the active branch. Filling the hold
        // while typing must not move keyboard focus to a different row.
        bool previous=GUI.enabled;
        try
        {
            GUI.enabled=false;
            Text(box,value,button,muted);
            GUI.Button(box,GUIContent.none,GUIStyle.none);
        }
        finally { GUI.enabled=previous; }
        return false;
    }

    private static void StoreTable(List<Offer> rows,ref Vector2 offset,bool waiting)
    {
        // All column positions below are in scroll-content coordinates.
        // Leave the last 28 px to Unity's vertical scrollbar.
        float control=review?355:543;
        Text(new Rect(34,132,210,24),"ITEM",eyebrow,muted);
        Text(new Rect(26+control-148,132,137,24),"LIST PRICE",smallPrice,muted);
        Text(new Rect(26+control,132,128,24),"QUANTITY",prompt,muted);
        if(review)Text(new Rect(26+490,132,112,24),"SUBTOTAL",smallPrice,muted);
        int height=rows.Count*RowHeight;
        offset.y=Mathf.Clamp(offset.y,0,Math.Max(0,height-ViewHeight));
        offset=GUI.BeginScrollView(new Rect(26,157,708,ViewHeight),offset,new Rect(0,0,680,Math.Max(height,ViewHeight)));
        try
        {
            if(rows.Count==0)Text(new Rect(10,22,660,38),"No matches. Try another name or clear the search.",storeNote,Paper);
            // Keep every cart input's IMGUI control ID stable while scrolling.
            // Only the much longer, read-only catalogue needs virtual rows.
            int first=review ? 0 : Math.Max(0,(int)(offset.y/RowHeight));
            int end=review ? rows.Count : Math.Min(rows.Count,first+7);
            for(int i=first;i<end;i++)
            {
                var offer=rows[i];
                int count=TitanStore.Units(offer), limit=TitanStore.Limit(offer);
                float y=i*RowHeight;
                var row=new Rect(0,y,680,38);
                bool focus=offer==chosen;
                Fill(row,focus || row.Contains(UnityEngine.Event.current.mousePosition)?Slate:i%2==0?stripe:Ink);
                if(count>0 || focus)Fill(new Rect(0,y,3,38),focus?Gold:Mint);
                TrackerLine(new Rect(9,y,control-157,38),offer.Name,product,Paper);
                TrackerLine(new Rect(control-148,y,137,38),Rate(offer),smallPrice,muted);
                if(GUI.Button(new Rect(0,y,control-5,38),GUIContent.none,GUIStyle.none))
                {
                    chosen=offer;
                    GUI.FocusControl(null);
                }
                if(!review && count==0)
                {
                    int add=Math.Min(limit,TitanStore.InitialUnits(offer));
                    if(LotKey(new Rect(control,y+3,128,32),waiting?"Locked":add>0?$"+  Add {add}":"Hold full",
                        !waiting && add>0))Adjust(offer,1);
                    continue;
                }
                if(LotKey(new Rect(control,y+3,32,32),"−",!waiting && count>0))Adjust(offer,-1);
                var field=new Rect(control+34,y+3,60,32);
                if(review && !waiting)UnitEditor(offer,count,limit,field);
                else TrackerLine(field,count.ToString(),button,Mint);
                if(LotKey(new Rect(control+96,y+3,32,32),"+",!waiting && count<limit))Adjust(offer,1);
                if(!review)continue;
                TrackerLine(new Rect(488,y,114,38),$"{TitanStore.LineCost(offer):N0} cr",price,Gold);
                if(!waiting && Key(new Rect(608,y+3,72,32),"Remove"))Adjust(offer,-count);
            }
        }
        finally { GUI.EndScrollView(); }
    }
}
