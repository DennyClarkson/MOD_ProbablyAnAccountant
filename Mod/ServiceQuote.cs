using System;
using System.Collections.Generic;

namespace ProbablyAccountant
{
    internal static class ServiceQuote
    {
        // PlayerStore.EndDay refreshes costs and decrements cooldowns.
        // Neither that method nor StoreService.UpdateCost is a getter.
        // Before the night screen, mirror its mandatory/cooldown defaults.
        internal static decimal? Total(PlayerStore store,bool billOpen)
        {
            if(store==null || store.storeState!=PlayerStore.StoreState.CLOSED ||
                store.storeService==null || store.storeService.Count==0) return null;
            var ids=new HashSet<string>(StringComparer.Ordinal);
            decimal total=0;
            foreach(var service in store.storeService)
            {
                if(service==null) return null;
                if(!service.unlocked) continue;
                if(string.IsNullOrEmpty(service.id) || !ids.Add(service.id) || service.currentCooldown<0) return null;
                bool selected=billOpen?service.isUsing:
                    service.currentCooldown==0 && (service.isMandatory || service.isUsing);
                if(!selected) continue;
                // These two are recalculated when the native bill is opened,
                // after any evening changes to the machines or debris.
                if(!billOpen && (service.id==StoreService.CURRENT_CONVERTER_SERVICE ||
                   service.id==StoreService.DEBRIS_REMOVAL_SERVICE)) return null;
                if(service.cost<0) return null;
                total+=service.cost;
                if(total>int.MaxValue) return null;
            }
            return total;
        }
    }
}
