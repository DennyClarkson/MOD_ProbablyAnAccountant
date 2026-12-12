using System.Collections.Generic;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static void ServiceQuotes()
        {
            var book=Start();
            var before=Storage.Encode(book,null,null);
            decimal? Read(bool open=false)=>ServiceQuote.Total(Store,open);
            StoreService Row(string id,int price)=>new StoreService{id=id,cost=price,isUsing=true,unlocked=true};
            Store.storeState=PlayerStore.StoreState.CLOSED;
            Check(Read()==null && ServiceQuote.Total(null,false)==null,"missing service list");
            var list=Store.storeService=new List<StoreService>();
            Check(Read()==null,"uninitialised service list");
            var lights=Row(StoreService.POWER_SERVICE,7);
            var insurance=Row("insurance",5);
            var clean=Row("clean",5);
            list.AddRange(new[]{lights,insurance,clean});
            Store.storeState=PlayerStore.StoreState.MORNING;
            Check(Read()==null,"morning rates still belong to last night");
            Store.storeState=PlayerStore.StoreState.OPEN;
            Check(Read()==null && Read(true)==null,"no current quote before closing");
            Store.storeState=PlayerStore.StoreState.CLOSED;
            Check(Read()==17 && Read(true)==17,"closed shop, three selected services");
            lights.isUsing=false;
            Check(Read()==10,"unselected services");
            lights.isMandatory=true;
            Check(Read()==17 && !lights.isUsing,"native mandatory default without writing");
            clean.currentCooldown=1;
            Check(Read()==12 && clean.currentCooldown==1,"no advance of service cooldowns");
            Check(Read(true)==10,"visible bill reflects actual ticks only");
            insurance.unlocked=false;
            Check(Read()==7,"locked service");
            lights.cost=0;
            Check(Read()==0,"confirmed free service");
            lights.cost=7;
            var change=Row(StoreService.CURRENT_CONVERTER_SERVICE,30);
            list.Add(change);
            Check(Read()==null && Read(true)==35,"converter refreshes on the native bill");
            change.id=StoreService.DEBRIS_REMOVAL_SERVICE;
            Check(Read()==null && Read(true)==35,"debris refreshes on the native bill");
            change.id="other";
            Check(Read()==37,"unfamiliar selected service has a visible quote");
            change.id=lights.id;
            Check(Read()==null,"duplicate service");
            change.id="other";
            change.cost=int.MaxValue;
            Check(Read()==null,"inconsistent total");
            change.cost=-4;
            Check(Read()==null,"invalid charge");
            change.cost=2; change.currentCooldown=-1;
            Check(Read()==null,"invalid cooldown");
            change.currentCooldown=0;
            list.Add(null);
            Check(Read()==null,"damaged service list");
            Check(before==Storage.Encode(book,null,null) && Store.playerCash==100,"no ledger or cash mutation");
        }
    }
}
