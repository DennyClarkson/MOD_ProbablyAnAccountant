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

        public static void Run(string enCsv,string zhCsv)
        {
            const string id="topical_bandage_item", lot="item/42/"+id;
            var zh=new Locale("zh");
            var en=new Locale("en");
            var ja=new Locale("ja");
            ModHelper.English=enCsv;
            ModHelper.Chinese=zhCsv;
            var locales=LocalizationSettings.AvailableLocales.Locales;
            locales.AddRange(new[]{en,zh,ja});
            zh.Table.Add("item_topical_bandage_name","测试绷带");
            en.Table.Add("item_topical_bandage_name","Sample wrap");
            ja.Table.Add("item_topical_bandage_name","テスト");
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
            Equal("Sample wrap  #42 ×2 -> Commissary credit ×5",Details(lot+" ×2 → "+Book.CommissaryKey+" ×5"));
            Equal("Charge · Sample wrap  #42",Lot("power/"+lot));
            Equal("Tape 3D  #5",Lot("item/5/cassette3d"));
            L.Language="简体中文";
            Prepare();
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
            Console.WriteLine("PASS: {0} offline item label checks.",checks);
        }
    }
}
