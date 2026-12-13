using System;
using System.Collections.Generic;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using static ProbablyAccountant.ItemNames;

namespace ProbablyAccountant
{
    public static class ItemLabelTests
    {
        static int checks;
        static void Check(bool ok,string message)
        {
            if(!ok) throw new Exception(message);
            checks++;
        }
        static void Equal(string want,string got) => Check(want==got,"Expected ["+want+"], got ["+got+"]");

        static void BottleTrail()
        {
            var b=new Book("sale-trace",8);
            b.Opening(A.Cash,249);
            var bottle=new Part("item/398/wine_bottle","wine_bottle",1,110);
            var empty=new Part(bottle.Key,bottle.Type,1,10);
            var water=new Part("item/114/water","water",1,24);
            var berry=new Part("item/401/wine_berry","wine_berry");
            b.Gift("received",empty);
            int received=b.Journal.Count-1;
            b.Buy("paid-water",24,water); b.Gift("fruit",berry);
            b.Close(8,b.Cash);
            int fill=b.Journal.Count;
            b.BottleInputs(b.Id("wine.water"),empty,new[]{water},false);
            int start=b.Journal.Count;
            b.BottleInputs(b.Id("wine.start"),empty,new[]{berry},true);
            b.Close(9,b.Cash);
            var before=Storage.Encode(b,null,null);
            int done=b.Journal.Count;
            b.Finish(b.Id("wine.finish"),bottle.Key,bottle);
            b.Close(10,b.Cash);
            string branch=Storage.Encode(b,(_,__)=>throw new Exception("expected inline"),_=>null);
            int sale=b.Journal.Count;
            b.Sell(b.Id("customer"),116,bottle);
            b.Buy("same-number-again",4,empty);
            L.Language="简体中文"; Prepare();
            string Caption(int i) => At(b,bottle.Key,i);
            Equal("酒瓶  #398",Caption(received));
            Equal("装水酒瓶  #398",Caption(fill));
            Equal("发酵中  #398",Caption(start));
            Equal("成品酒  #398",Caption(done));
            Equal("发酵中  #398 -> 成品酒  #398 ×1",Details(b.Journal[done].Item,b,done));
            Equal("成品酒  #398 ×1",Details(b.Journal[sale].Item,b,sale));
            Equal("酒瓶  #398",At(b,bottle.Key));
            Equal("酒瓶  #398",Caption(sale+1));
            Check(b.Journal[sale].SaleGross==92,"Historical labels affected gross profit");
            L.Language="English"; Prepare();
            Equal("Finished wine  #398",Caption(sale));
            Equal("Wine bottle  #398",Caption(received));
            Equal("Wine bottle  #39",At(b,"item/39/wine_bottle",sale));
            Equal("Wine bottle",At(b,"pool/wine_bottle",sale));
            b=Storage.Decode(branch,"sale-trace",_=>null);
            Equal("Finished wine  #398",At(b,bottle.Key));
            Check(b.Drink(b.Id("personal.drink"),bottle,empty),"Drink on a different branch");
            Equal("Empty wine bottle  #398",At(b,bottle.Key));
            Equal("Finished wine  #398",Caption(done));
            b=Storage.Decode(branch,"sale-trace",_=>null);
            foreach(string cause in new[]{"theft","seizure","trash","front.clear","repo","afterhours.abandon"})
            {
                b.Use(b.Id(cause),bottle,A.Loss);
                Equal("Finished wine  #398",Caption(sale));
                Equal("Finished wine  #398 ×1",Details(b.Journal[sale].Item,b,sale));
                b.Buy("reacquire",4,empty);
                Equal("Wine bottle  #398",At(b,bottle.Key));
                Equal("Finished wine  #398",Caption(sale));
                b=Storage.Decode(branch,"sale-trace",_=>null);
            }
            b.Use(b.Id("theft.mismatch"),bottle,A.Loss);
            Equal("Wine bottle  #398",Caption(sale));
            b=Storage.Decode(branch,"sale-trace",_=>null);
            for(int i=0;i<80;i++) b.Post(b.Id("other"),A.Cash,A.Capital,1,Flow.Financing);
            Equal("Finished wine  #398",At(b,bottle.Key));
            b.Issue(b.Id("wine.check"),bottle.Key);
            Equal("Wine bottle  #398",At(b,bottle.Key));
            b=Storage.Decode(branch,"sale-trace",_=>null);
            b.ResumeAfterGap(13);
            b.Import(empty,10);
            b.Sell(b.Id("sale-again"),10,empty);
            Equal("Wine bottle  #398",At(b,bottle.Key));
            Equal("Finished wine  #398",Caption(done));
            foreach(string suffix in new[]{"/bloomberry","/gloomberry","/unknown"})
            {
                b=Storage.Decode(before,"sale-trace",_=>null);
                b.Finish(b.Id("wine.finish")+suffix,bottle.Key,bottle);
                b.Close(10,b.Cash);
                b=Storage.Decode(Storage.Encode(b,null,null),"sale-trace",_=>null);
                string name=suffix=="/bloomberry"?"Sample berry wine":suffix=="/gloomberry"?"Another wine":"Finished wine";
                b.Use(b.Id("theft"),bottle,A.Loss);
                Equal("Fermenting wine  #398",Caption(start));
                Equal(name+"  #398",Caption(done));
                Equal(name+"  #398",Caption(sale));
                b.Buy("back",4,empty);
                Equal("Wine bottle  #398",At(b,bottle.Key));
                L.Language="简体中文";Prepare();
                Equal((suffix=="/bloomberry"?"测试莓果酿":"成品酒")+"  #398",Caption(sale));
                L.Language="English";Prepare();
            }
        }

        public static void Run(string enCsv,string zhCsv,string reports)
        {
            const string id="topical_bandage_item", lot="item/42/"+id;
            var zh=new Locale("zh");
            var en=new Locale("en");
            var ja=new Locale("ja");
            ModHelper.English=enCsv;
            ModHelper.Chinese=zhCsv;
            L.Language="English";
            Equal("{0}    Days {1} to {2}",L.T("xlHeading"));
            Equal("{0}    第 {1} 至 {2} 天",L.Lookup("zh","xlHeading"));
            Equal("Daily    Days 3 to 9",L.T("xlHeading","Daily",3,9));
            L.Language="简体中文";
            Equal("{0}    第 {1} 至 {2} 天",L.T("xlHeading"));
            Equal("{0}    Days {1} to {2}",L.Lookup("en","xlHeading"));
            Equal("简体中文",L.Language);
            var locales=LocalizationSettings.AvailableLocales.Locales;
            locales.AddRange(new[]{en,zh,ja});
            zh.Table.Add("item_wine_bloomberry_name","测试莓果酿");
            en.Table.Add("item_wine_bloomberry_name","Sample berry wine");
            en.Table.Add("item_wine_gloomberry_name","Another wine");
            zh.Table.Add("item_topical_bandage_name","测试绷带");
            en.Table.Add("item_topical_bandage_name","Sample wrap");
            ja.Table.Add("item_topical_bandage_name","テスト");
            zh.UI.Add("ui_aug_guide_name","测试指南");
            en.UI.Add("ui_aug_guide_name","Sample guide");
            zh.UI.Add("book_hand_name","手册");
            zh.Mechanic.Add("husbandry_cage_name","兽笼");
            en.Mechanic.Add("husbandry_cage_name","Cage");
            zh.Table.Add("husbandry_mouse_trap_name","捕鼠器");
            en.Table.Add("husbandry_mouse_trap_name","Mouse trap");
            zh.Table.Add("husbandry_vacuum_robot_name","吸尘机");
            zh.Table.Add("husbandry_feces_medium_name","中型");
            zh.Table.Add("livestock_feed_dispenser_name","喂食器");
            zh.Table.Add("item_hemostatic_bandage_name","第二种");
            zh.Table.Add("item_bandage_name","第一种");
            zh.Table.Add("item_genetic_scanner_name","样例设备");
            zh.Table.Add("item_test_name","Must not match test_item");
            zh.Table.Add("item_bad_name","<b>fake</b>");
            zh.Table.Add("item_dynamic_name","Smart value",true);
            zh.Table.Add("item_format_name","Test {count}");
            zh.Table.Add("item_empty_name"," ");
            zh.Table.Add("item_control_name","One\nTwo");
            ModHelper.Selected=zh;
            L.Language="Auto";
            Prepare();
            Equal("测试绷带  #42",Lot(lot));
            Equal("测试绷带  #43",Lot("item/43/"+id));
            Check(zh.Table.Queries==2,"Repeated lookups of one identifier in a single render");
            Equal("测试指南  #744",Lot("item/744/aug_id_guide"));
            Equal("手册",Lot("pool/hand_guide"));
            Equal("兽笼",Lot("pool/animal_cage"));
            Equal("捕鼠器  #1177",Lot("item/1177/mouse_trap"));
            Equal("吸尘机",Lot("pool/vacuum_robot"));
            Equal("中型",Lot("pool/feces"));
            Equal("喂食器",Lot("pool/animal_feeder"));
            Equal("第二种",Lot("pool/hemostatic_bandage_item"));
            Equal("第一种",Lot("pool/bandage_item"));
            Equal("样例设备  #7",Lot("item/7/gene_scanner"));
            Equal("test item  #7",Lot("item/7/test_item"));
            foreach(string key in new[]{"bad","dynamic","format","empty","control"})
                Equal(key+"  #7",Lot("item/7/"+key));
            Check(PlayerStore.Reads==0,"Label lookup initialized the store");
            ModHelper.Selected=ja;
            Prepare();
            Equal("テスト  #42",Lot(lot));

            L.Language="English";
            Prepare();
            Equal("Sample wrap  #42",Lot(lot));
            Equal("Sample guide  #744",Lot("item/744/aug_id_guide"));
            Equal("Cage",Lot("pool/animal_cage"));
            Equal("Mouse trap  #1177",Lot("item/1177/mouse_trap"));
            Equal("Sample wrap  #42 ×2 -> Commissary credit ×5",Details(lot+" ×2 → "+Book.CommissaryKey+" ×5"));
            Equal("Charge · Sample wrap  #42",Lot("power/"+lot));
            Equal("Tape 3 (corrupted)  #5",Lot("item/5/cassette3d"));
            Equal("Tape 14 (damaged)  #990",Lot("item/990/cassette14l"));
            Equal("Tape 1  #42",Lot("item/42/cassette1"));
            Equal("Dismantling step #51",Lot("dismantle/stage#51"));
            Equal("Night dismantling #75",Lot("deconstruct/batch/item/102/deconstructor#75"));
            Equal("Furnace batch #73",Lot("furnace/batch#73"));
            Equal("Recycling batch #12",Lot("recycle/batch/pool/recycler#12"));
            Equal("Recipe #458",Lot("recipe#458"));
            Equal("recipe#unknown",Lot("recipe#unknown"));
            Equal("Dismantling batch #322",Lot("dismantle/batch#322"));
            foreach(var other in new[]{"cassette1x","cassette15","cassette01","cassette","cassetted","cassette0"})
                Equal(other,Lot("pool/"+other));
            L.Language="简体中文";
            Prepare();
            Equal("磁带 14（受损）  #990",Lot("item/990/cassette14l"));
            Equal("分步拆解 #51",Lot("dismantle/stage#51"));
            Equal("夜间拆解 #75",Lot("deconstruct/batch/item/102/deconstructor#75"));
            Equal("熔炉批次 #73",Lot("furnace/batch#73"));
            Equal("回收批次 #12",Lot("recycle/batch/pool/recycler#12"));
            Equal("手工制作 #458",Lot("recipe#458"));
            Equal("整机拆解 #322",Lot("dismantle/batch#322"));
            Equal("测试绷带  #42",Lot(lot));
            Equal("配给站额度",Lot(Book.CommissaryKey));
            Check(ModHelper.Selected==ja,"Overrode the game's locale");

            // A third-party factory owns this ID, even if vanilla has an alias.
            DirectoryMaster.ModdedId=id;
            var owner=ModSourceHelper.Owner;
            owner.Localization["zh"]=new Dictionary<string,string>{{"item_"+id+"_name","模组样例"}};
            owner.Localization["en"]=new Dictionary<string,string>{{"item_"+id+"_name","Mod example"}};
            Prepare();
            Equal("模组样例  #42",Lot(lot));
            owner.Localization["zh"].Clear();
            Prepare();
            Equal("Mod example  #42",Lot(lot));
            owner.Localization["en"].Clear();
            Prepare();
            Equal("topical bandage item  #42",Lot(lot));
            Check(DirectoryMaster.Invocations==0,"Ran a mod's item factory");
            DirectoryMaster.ModdedId=null;

            PlayerStore.HasInstance=true;
            var store=PlayerStore.Instance;
            store.soldItemsTracker.Add(new SoldItem{itemUniqueId=42,itemId="legacy",itemName="First sale"});
            store.soldItemsTracker.Add(new SoldItem{itemUniqueId=43,itemId="legacy",itemName="Second sale"});
            store.itemDisplayNameCache["legacy"]="Generic";
            Prepare();
            Equal("legacy  #42",Lot("item/42/legacy"));
            L.Language="Auto";
            Prepare();
            Equal("First sale  #42",Lot("item/42/legacy"));
            Equal("Second sale  #43",Lot("item/43/legacy"));
            Equal("Generic  #44",Lot("item/44/legacy"));
            Equal("other  #42",Lot("item/42/other"));
            Equal("Generic",Lot("pool/legacy"));
            store.soldItemsTracker.Clear();
            Prepare();
            Equal("Generic  #42",Lot("item/42/legacy"));
            Check(store.itemDisplayNameCache.Count==1,"Wrote to the game's name cache");

            Clear();
            LocalizationSettings.StringDatabase.Offline=true;
            Prepare();
            Prepare();
            Equal("topical bandage item  #42",Lot(lot));
            Check(Main.Warnings==1,"Repeated table failure warning");
            LocalizationSettings.StringDatabase.Offline=false;
            Prepare();
            Equal("テスト  #42",Lot(lot));
            ja.Table.Add("item_"+id+"_name","Exact");
            Prepare();
            Equal("Exact  #42",Lot(lot));
            string missing=Lot("item/123456789/unknown_extended_name_from_a_removed_mod");
            Check(Brief(missing).EndsWith("#123456789") && Short(missing).EndsWith("#123456789"),
                "Unknown item lost its ID when cropped");
            Equal("item/42/",Lot("item/42/"));
            Equal("",Lot(null));
            BottleTrail();
            LotIndexTests.Run();
            Console.WriteLine("PASS: {0} offline item label checks.",checks);
            Reader.TestExports(reports,zh,en);
        }
    }
}
