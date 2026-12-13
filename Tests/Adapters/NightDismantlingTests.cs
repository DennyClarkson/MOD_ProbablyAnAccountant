using System;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        sealed class NightRun
        {
            internal Book Ledger=Start();
            internal readonly GameItem Device, Body;
            internal readonly GameGridInventory Output=EmporiumEntry.Instance.afterhourInventory;
            internal readonly GameInventory Input;
            internal object State;

            internal NightRun(int cost=60)
            {
                Device=Stock.Add("deconstructor",uniqueId:8);
                Input=Device.children;
                Body=Input.Add("ruined_machine_small",1,40,9);
                Body.tags["RUINED_MACHINE_V2_TAG"]=1;
                Buy(Body,cost);
            }

            internal void Begin()
            {
                object[] args={Device,Input,Output,null};
                Machine("Deconstruct","Prefix",args);
                State=args[3];
                Machine("Strip","Prefix",Body);
            }

            internal void End()
            {
                Machine("Completed","Prefix",Device);
                Machine("Completed","Prefix",Device);
                Machine("Deconstruct","Finalizer",State);
            }

            internal GameItem Produce(string id,int weight)
            {
                Machine("MaterialYield","Prefix",Output,id);
                return Output.Add(id,value:weight);
            }

            internal GameItem Reveal(string id="system_module_quality",int number=23,int value=10)
            {
                Body.tags["RUINED_MACHINE_REVEALED_TAG"]=1;
                return Body.children.Add(id,1,value,number);
            }

            internal void Carry(GameItem module,bool success=true)
            {
                Machine("Carried","Prefix",module,Output);
                if(success) module.MoveTo(Output);
                Machine("Carried","Postfix",module,Output,success);
            }

            internal void Pack(GameItem item,GameItem tray,bool consumed=true,int growth=1)
            {
                Machine("Carried","Prefix",item,Output);
                object[] args={tray.parentInventory,null};
                Machine("PackReceipt","Prefix",args);
                tray.tags["packed"]+=growth;
                tray.unitValue+=item.unitValue;
                Machine("PackReceipt","Postfix",tray.parentInventory,(long)item.unitValue,true,args[1]);
                if(consumed) item.Destroy();
                Machine("Carried","Postfix",item,Output,true);
            }
        }

        static void NightRoutes()
        {
            // TryPackSpill creates the first pack in a different inventory
            // and reuses that same object for the next material.
            {
                var n=new NightRun(50);
                var b=n.Ledger;
                var grid=new GameGridInventory();
                GameItem pack=null;
                n.Begin();
                for(int i=1;i<=2;i++)
                {
                    Machine("MaterialYield","Prefix",n.Output,"scrap_metal");
                    object[] args={grid,null};
                    Machine("PackReceipt","Prefix",args);
                    if(i==1)
                    {
                        pack=grid.Add("compacted_scrap_metal",value:0);
                        pack.tags["pack"]=1;
                        EmporiumEntry.Instance.aliases.Add(pack);
                    }
                    pack.tags["packed"]=i;
                    pack.unitValue+=5;
                    Machine("PackReceipt","Postfix",grid,5L,true,args[1]);
                }
                n.End();
                Check(b.Lots[Economy.Key(pack)].Net==10 && b.Lots[Economy.Key(pack)].Qty==2 &&
                    b.Lots[Economy.Key(n.Body)].Net==40 && b.Balance(A.Suspense)==0,
                    "night salvage follows two units to one new overflow pack");
            }
            foreach(string id in new[]{"node_medium","module_extractor","module_extractor_advanced",
                "module_bay_expansion_kit","module_programmer","system_capped_neural_core"})
            {
                var n=new NightRun(60);
                n.Begin();
                var reward=n.Reveal(id);
                Machine("Carried","Prefix",reward,n.Output);
                Call(typeof(Economy),"StockDelivery","Prefix",n.Output,reward);
                reward.MoveTo(Stock);
                Call(typeof(Economy),"StockDelivery","Postfix",n.Output,reward);
                Machine("Carried","Postfix",reward,n.Output,true);
                var cell=n.Reveal("energy_credit",24);
                cell.tags[PowerHelper.POWER_SOURCE_ITEM_TAG]=1;
                cell.tags[PowerHelper.POWER_SOURCE_ITEM_ENERGY]=cell.charge=4;
                n.End();
                var b=n.Ledger;
                Check(b.Lots[Economy.Key(n.Body)].Net==40 && b.Lots[Economy.Key(reward)].Net==10 &&
                    b.Lots[Economy.Key(cell)].Net==6 && b.Lots["power/"+Economy.Key(cell)].Net==4 &&
                    b.Balance(A.Suspense)==0,"night salvage overflow and a cell still inside, "+id);
            }
            foreach(string route in new[]{"output","overflow","alive","extra","lost"})
            {
                var n=new NightRun(60);
                var b=n.Ledger;
                var old=n.Body.children.Add("common_electronic",1,30);
                Buy(old,7);
                var grid=route=="output"?n.Output:new GameGridInventory();
                var tray=grid.Add("common_electronic_tray",1,100);
                if(grid!=n.Output) EmporiumEntry.Instance.aliases.Add(tray);
                tray.tags["pack"]=1;
                tray.tags["packed"]=2;
                Buy(tray,9);
                n.Begin();
                n.Pack(old,tray);
                var fresh=n.Reveal("common_electronic",0,5);
                n.Pack(fresh,tray,route!="alive",route=="extra"?2:1);
                var wire=n.Produce("wire",15);
                if(route=="lost") tray.Destroy();
                n.End();
                if(route=="output" || route=="overflow")
                    Check(!b.Lots.ContainsKey(Economy.Key(old)) && b.Lots[Economy.Key(tray)].Net==21 &&
                        b.Lots[Economy.Key(tray)].Qty==4 && b.Lots[Economy.Key(n.Body)].Net==40 &&
                        b.Lots[Economy.Key(wire)].Net==15 && b.Balance(A.Suspense)==0 &&
                        b.Journal.Count(e=>e.Kind==Kind.Move)==1,
                        "night salvage separates known cost and new material in "+route+" tray");
                else Check(b.Journal.Last().Kind==Kind.Issue && b.Lots[Economy.Key(old)].Net==7 &&
                    b.Lots[Economy.Key(tray)].Net==9,"night salvage rejects unmatched pack "+route);
            }
        }

        static void NightSalvageReplay()
        {
            NightRoutes();
            var n=new NightRun();
            var b=n.Ledger;
            var panel=n.Body.children.Add("rm_access_panel",1,0,77);
            panel.tags["RUINED_COMPONENT_TAG"]=1;
            n.Begin();
            panel.Destroy();
            var wire=n.Produce("wire",10);
            var module=n.Reveal();
            n.End();
            Check(b.Lots[Economy.Key(n.Body)].Net==40 && b.Lots[Economy.Key(wire)].Net==10 &&
                b.Lots[Economy.Key(module)].Net==10 && !b.Lots.ContainsKey(Economy.Key(panel)) &&
                b.Balance(A.Wip)==0 && b.Balance(A.Suspense)==0 && b.Cash==40 && !b.Journal.Last().Missing,
                "night salvage partial body, newly visible module and structural panel");
            Check(b.Journal.Count(e=>e.Id.StartsWith("deconstruct.finish#"))==1,
                "night salvage duplicate machine callback ignored");
            b.Close(1,Store.playerCash);
            b=Reload(b);
            n.Begin();
            n.Carry(module);
            n.Body.Destroy();
            var metal=n.Produce("scrap_metal",20);
            n.End();
            Check(b.Lots[Economy.Key(module)].Net==10 && b.Lots[Economy.Key(metal)].Net==40 &&
                b.Lots[Economy.Key(wire)].Net==10 && !b.Lots.ContainsKey(Economy.Key(n.Body)) &&
                b.Balance(A.Wip)==0 && b.Balance(A.Suspense)==0,
                "night salvage second night moves known module intact and finishes remaining cost");
            b.Close(2,Store.playerCash);
            var p=new Report(Reload(b),1,2);
            Check(p.Profit==0 && p.CashCheck==0 && p.EquityCheck==0 && p.End.Inventory==60,
                "night salvage reload closes both days without extra income or cash");

            n=new NightRun(50);
            b=n.Ledger;
            n.Begin();
            var cell=n.Reveal("energy_credit");
            cell.tags[PowerHelper.POWER_SOURCE_ITEM_TAG]=1;
            cell.tags[PowerHelper.POWER_SOURCE_ITEM_ENERGY]=cell.charge=4;
            n.Carry(cell);
            n.End();
            Check(b.Lots[Economy.Key(n.Body)].Net==40 && b.Lots[Economy.Key(cell)].Net==6 &&
                b.Lots["power/"+Economy.Key(cell)].Net==4 && b.Balance(A.Wip)==0,
                "night salvage new cell splits stored energy from shell exactly once");

            n=new NightRun();
            b=n.Ledger;
            var pack=n.Output.Add("compacted_scrap_metal",1,100);
            pack.tags["pack"]=1;pack.tags["packed"]=2;
            Buy(pack,8);
            n.Begin();
            Machine("MaterialYield","Prefix",n.Output,"scrap_metal");
            pack.tags["packed"]++;pack.unitValue+=5;
            wire=n.Produce("wire",15);
            n.End();
            Check(b.Lots[Economy.Key(pack)].Net==13 && b.Lots[Economy.Key(pack)].Qty==3 &&
                b.Lots[Economy.Key(wire)].Net==15 && b.Lots[Economy.Key(n.Body)].Net==40,
                "night salvage uses incremental pack value and preserves its prior cost");

            n=new NightRun(0);b=n.Ledger;
            n.Begin();
            module=n.Reveal();
            n.Carry(module);
            n.End();
            Check(!b.Journal.Last().Missing && b.Lots[Economy.Key(module)].Net==0 &&
                b.Lots[Economy.Key(n.Body)].Net==0,"night salvage known free body stays free");

            n=new NightRun(15);b=n.Ledger;
            module=n.Body.children.Add("system_module_quality",1,10,23);
            Buy(module,5);
            int count=b.Journal.Count;
            n.Begin();
            n.Carry(module);
            n.End();
            Check(b.Journal.Count==count && b.Lots[Economy.Key(module)].Net==5 &&
                b.Lots[Economy.Key(n.Body)].Net==15,
                "night salvage intact transfer alone creates no turnover");

            n=new NightRun(30);b=n.Ledger;
            var second=n.Input.Add("ruined_machine_large",1,60,10);
            second.tags["RUINED_MACHINE_V2_TAG"]=1;
            Buy(second,36);
            n.Begin();
            string job=OtherProduction.PowerJob(b,n.Device);
            b.Power(b.Id("meter"),job,4);
            Store.playerCash-=4;
            n.Body.Destroy();
            metal=n.Produce("scrap_metal",8);
            Machine("Strip","Prefix",second);
            wire=n.Produce("wire",2);
            n.End();
            Check(!b.Lots.ContainsKey(Economy.Key(n.Body)) && b.Lots[Economy.Key(second)].Net==60 &&
                b.Lots[Economy.Key(metal)].Net==8 && b.Lots[Economy.Key(wire)].Net==2 &&
                b.Cash==30 && b.Balance(A.Wip)==0 && b.Balance(A.Expense)==0 && b.Balance(A.Suspense)==0,
                "night salvage one draw split over completed and partial bodies in a single cycle");

            n=new NightRun(50);b=n.Ledger;
            n.Begin();
            job=OtherProduction.PowerJob(b,n.Device);
            b.Power(b.Id("meter"),job,2);
            Store.playerCash-=2;
            n.End();
            Check(b.Lots[Economy.Key(n.Body)].Net==52 && b.Cash==48 && b.Balance(A.Wip)==0 &&
                b.Balance(A.Suspense)==0,"night salvage no yield keeps observed power on the body");

            n=new NightRun(30);b=n.Ledger;
            n.Begin();
            job=OtherProduction.PowerJob(b,n.Device);
            b.Power(b.Id("meter"),job,3);
            Store.playerCash-=3;
            n.Carry(n.Reveal(),false);
            n.End();
            Check(b.Lots[Economy.Key(n.Body)].Net==30 && b.Cash==67 && b.Balance(A.Wip)==0 &&
                b.Balance(A.Suspense)==3 && b.Journal.Count(e=>e.Id.StartsWith("deconstruct.review#"))==1,
                "night salvage rejected transfer isolates one draw only");

            foreach(string failed in new[]{"missing","other","failed","reuse","duplicate","changed","host","no-section",
                "aborted","post-only","repeat","changed-body","changed-known","existing-material",
                "moved-back","missing-pool","id-collision","lost-receipt"})
            {
                n=new NightRun(30);
                b=n.Ledger;
                var owned=Stock.Add("system_module_quality",1,10,80);
                if(failed=="changed-known") owned.MoveTo(n.Body.children);
                if(failed=="missing-pool") n.Output.Add("wire",2,5);
                if(failed=="id-collision") Stock.Add("system_module_quality",1,10,23);
                var loose=Stock.Add("wire",1,5);
                n.Begin();
                switch(failed)
                {
                    case "aborted": module=n.Reveal();Machine("Carried","Prefix",module,n.Output);module.MoveTo(n.Output);break;
                    case "post-only": module=n.Reveal();module.MoveTo(n.Output);
                        Machine("Carried","Postfix",module,n.Output,true);break;
                    case "repeat": module=n.Reveal();n.Carry(module);n.Carry(module);break;
                    case "changed-body": n.Body.unitCount++;break;
                    case "changed-known": owned.unitCount++;break;
                    case "existing-material": Machine("MaterialYield","Prefix",n.Output,"wire");loose.MoveTo(n.Output);break;
                    case "moved-back": module=n.Reveal();n.Carry(module);module.MoveTo(n.Body.children);break;
                    case "missing-pool": Machine("MaterialYield","Prefix",n.Output,"wire");n.Output.childItems.Single().unitCount++;break;
                    case "id-collision": n.Carry(n.Reveal());break;
                    case "lost-receipt": module=n.Reveal();n.Carry(module);module.MoveTo(Stock);break;
                    case "missing": Machine("MaterialYield","Prefix",n.Output,"metal");break;
                    case "other": n.Carry(n.Reveal("other_mod"));break;
                    case "failed": n.Carry(n.Reveal(),false);break;
                    case "reuse":
                        n.Body.tags["RUINED_MACHINE_REVEALED_TAG"]=1;
                        owned.MoveTo(n.Body.children);n.Carry(owned);break;
                    case "duplicate": n.Carry(n.Reveal());n.Carry(n.Reveal());break;
                    case "changed": module=n.Reveal();n.Carry(module);module.unitCount++;break;
                    case "host": module=n.Reveal();module.MoveTo(Stock);n.Carry(module);break;
                    case "no-section": n.Carry(n.Body.children.Add("system_module_quality",1,10,14));break;
                }
                n.End();
                Check(b.Journal.Last().Id.StartsWith("deconstruct.review#") &&
                    b.Lots[Economy.Key(n.Body)].Net==30 && b.Lots.Count==1 && b.Balance(A.Wip)==0,
                    "night salvage rejects ambiguous delivery "+failed);
            }
        }
    }
}
