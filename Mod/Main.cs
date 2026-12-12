using System;
using System.Linq;
using HarmonyLib;
using UnityEngine.SceneManagement;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    public sealed class Main : IMod
    {
        const string Key="ledger", LimitKey="ledger_limit", BackupLimitKey="ledger_limit_backup";
        static string recoveryMark;
        static ModLog log;
        static ModConfig config;
        static ConfigEntry<bool> desk,impair;
        static ConfigEntry<int> rate;
        static ConfigEntry<string> language;
        static PlayerStore owner;
        static Book book;
        static int sleeping,ownerSlot;
        static bool fresh,readOnly,detachPending;
        internal static bool Blocked { get; private set; }
        internal static int ClosedDay => Current?.LastClose(Current.Day-1)?.Seal.Day??0;
        internal static bool Desktop => desk.Value;
        static string RunFor(PlayerStore store) => string.IsNullOrEmpty(store.runID)?"slot:"+store.saveSlotId:store.runID;
        internal static Book Current => book!=null && PlayerStore.HasInstance && ReferenceEquals(owner,PlayerStore.Instance) &&
            owner.saveSlotId==ownerSlot && RunFor(owner)==book.Run ? book : null;
        internal static bool Impair => impair.Value;
        internal static int Rate => rate.Value;
        internal static void Warn(string message) => log.Warning(message);
        internal static void Open(bool reports) => Safe(()=>Reader.Open(reports));

        public void Init(ModManifest manifest)
        {
            log=new ModLog(manifest);
            config=ModHelper.GetConfig(Id);
            language=config.Define("language","Auto","CSA",()=>T("language"),choices:new[]{"Auto","简体中文","English"});
            desk=config.Define("desk",false,"CSA",()=>T("desktop"));
            impair=config.Define("impair",false,"CSA",()=>T("impair"));
            rate=config.Define("monthly_rate",12,"DCF",()=>T("rate"),1,60);
            Language=language.Value;
            language.OnChanged+=SetLanguage;
        }
        static void SetLanguage(string value) => Language=value;
        internal static void Switch(bool changeDesk)
        {
            if(changeDesk) desk.Set(!desk.Value);
            else language.Set(Language=="Auto"?"简体中文":Language=="简体中文"?"English":"Auto");
            config.Save();
            Entrances.Mount();
        }
        internal static void ToggleImpairment() { impair.Set(!impair.Value); config.Save(); }
        public void OnEnable()
        {
            ModHook.OnGameLoadedInit+=Reset;
            ModHook.OnGameLoadedLate+=Loaded;
            ModHook.OnNewGameStarted+=Begin;
            ModHook.OnGoingSleepEarly+=Sleep;
            ModHook.OnWakingUpLate+=Wake;
            SceneManager.sceneUnloaded+=SceneLeft;
            log.Log("CSA enabled "+ModHelper.GetGameVersion());
        }
        public void OnDisable()
        {
            ModHook.OnGameLoadedInit-=Reset;
            ModHook.OnGameLoadedLate-=Loaded;
            ModHook.OnNewGameStarted-=Begin;
            ModHook.OnGoingSleepEarly-=Sleep;
            ModHook.OnWakingUpLate-=Wake;
            SceneManager.sceneUnloaded-=SceneLeft;
            language.OnChanged-=SetLanguage;
            Reset();
        }
        static void SceneLeft(Scene scene)
        {
            if(!PlayerStore.HasInstance || !ReferenceEquals(owner,PlayerStore.Instance)) Reset();
        }
        static void Reset()
        {
            owner=null; book=null; sleeping=0; fresh=false; recoveryMark=null; Blocked=readOnly=detachPending=false;
            Economy.Reset(); Reader.Clear(); Entrances.Clear();
        }
        static void Safe(Action action)
        {
            try { action(); }
            catch(Exception ex) { Warn(ex.ToString()); }
        }
        static void Begin(string _)
        {
            Reset();
            owner=PlayerStore.HasInstance?PlayerStore.Instance:null;
            fresh=true;
        }
        static void Sleep() => sleeping=StoreStation.GetDayCounter();
        static void Wake() => log.Log("CSA wake "+StoreStation.GetDayCounter()+" / "+Economy.Cash);
        static void Mount()
        {
            var active=book;
            ModHelper.Delay(Id,.2f,()=>{ if(Current!=null && ReferenceEquals(active,Current)) Entrances.Mount(); });
        }
        static byte[] Read(string key) => ModHelper.ReadModDataFileBytes(Id,key);
        static void Write(string key,byte[] bytes) => ModHelper.WriteModDataFileBytes(Id,key,bytes);
        static int LimitedDay(string token,string key,int day)
        {
            string mark=ModHelper.GetModData(Id,key,null);
            if(mark=="") throw new InvalidOperationException("Empty checkpoint recovery limit");
            return Storage.RecoveryDay(token,mark,day);
        }
        static bool StageLimit(string key)
        {
            try
            {
                if(ModHelper.GetModData(Id,key,null)==recoveryMark) return true;
                ModHelper.SetModData(Id,key,recoveryMark);
                if(ModHelper.GetModData(Id,key,null)==recoveryMark) return true;
            }
            catch(Exception ex) { Warn(key+": "+ex.Message); }
            return false;
        }
        static void PreserveLimit()
        {
            // An unreadable pointer must remain intact. Retry the primary key
            // on every save even when a fallback was staged on a prior attempt.
            if(recoveryMark==null || StageLimit(LimitKey)) return;
            if(StageLimit(BackupLimitKey)) Warn("Checkpoint recovery limit staged in backup key");
            else Warn("Cannot persist checkpoint recovery limit. A future branch may return after reload. Restore a paired backup.");
        }
        static void ClearLimit(string key)
        {
            // The new pointer has already been verified. A leftover limit for
            // another token is harmless and can be removed on the next save.
            try
            {
                if(ModHelper.GetModData(Id,key,null)==null) return;
                ModHelper.RemoveModData(Id,key);
                if(ModHelper.GetModData(Id,key,null)!=null) Warn("Recovery limit cleanup pending: "+key);
            }
            catch(Exception ex) { Warn("Recovery limit cleanup pending: "+key+" "+ex.Message); }
        }
        static void DetachFuture()
        {
            // Keep the original cutoff until a replacement token is verified.
            // Removal and every later file or dictionary write can fail.
            detachPending=true;
            PreserveLimit();
            try { ModHelper.RemoveModData(Id,Key); }
            catch(Exception ex) { Warn("Unable to remove future checkpoint: "+ex.Message); }
            try
            {
                if(!string.IsNullOrEmpty(ModHelper.GetModData(Id,Key,""))) ModHelper.SetModData(Id,Key,"");
                detachPending=!string.IsNullOrEmpty(ModHelper.GetModData(Id,Key,""));
                if(detachPending) Warn("Future checkpoint still attached, retrying on save");
            }
            catch(Exception ex) { Warn("Unable to detach future checkpoint: "+ex.Message); }
        }
        static void Loaded() => Safe(()=>Load(false));
        static void Load(bool initial)
        {
            int day=StoreStation.GetDayCounter();
            var store=PlayerStore.Instance;
            string run=RunFor(store);
            string token=initial?"":ModHelper.GetModData(Id,Key,"");
            Book next=null;
            if(!string.IsNullOrEmpty(token))
            {
                int eligible=0;
                try {
                    // A prior partial write may have left both keys. Apply the
                    // earliest matching cutoff and never discard a corrupt limit.
                    eligible=LimitedDay(token,BackupLimitKey,LimitedDay(token,LimitKey,day));
                    next=Storage.RestoreForDay(token,run,eligible,Read,()=>{
                        recoveryMark=Storage.RecoveryMark(token,eligible);
                        DetachFuture();
                    });
                    if(next==null)
                    {
                        Blocked=true;
                        Warn("Checkpoint ahead of game, restarting ledger at day "+day);
                    }
                }
                catch(Exception ex)
                {
                    // Keep the original pointer available for recovery, even after
                    // the next save. Never scan for a newer file or another branch.
                    next=null; readOnly=Blocked=true;
                    recoveryMark=eligible>0?Storage.RecoveryMark(token,eligible):null;
                    PreserveLimit();
                    Warn("Unreadable checkpoint: "+ex.Message);
                }
            }
            else if(!initial && (ModHelper.GetModData(Id,LimitKey,null)!=null ||
                ModHelper.GetModData(Id,BackupLimitKey,null)!=null))
            {
                // A verified future branch was detached but its replacement
                // may never have been published. Keep that gap visible.
                Blocked=true;
                Warn("No checkpoint attached after recovery, restarting ledger at day "+day);
            }
            if(next==null || next.Day!=day)
            {
                if(next==null) next=new Book(run,day);
                else next.ResumeAfterGap(day);
                next.Opening(A.Cash,Economy.Cash);
                try { Economy.Import(next); }
                catch(Exception e) { next.Issue(next.Id("import")); Warn(e.ToString()); }
                if(Blocked) next.Issue(next.Id("checkpoint"));
            }
            else
            {
                try { Economy.Resume(next); }
                catch(Exception e) { next.Issue(next.Id("stock.review")); Warn(e.ToString()); }
            }
            next.Rate=rate.Value/100m;
            next.Reconcile(Economy.Cash);
            owner=store; ownerSlot=store.saveSlotId; book=next; fresh=false; sleeping=0;
            log.Log("CSA "+(initial?"new":"loaded")+" day="+book.Day+" cash="+book.Cash+" entries="+book.Journal.Count+
                " lots="+book.Lots.Count+" checkpoint="+token.Length+" probe="+ModHelper.GetModData(Id,"probe","-"));
            Mount();
        }
        static void CloseDay()
        {
            var b=Current;
            if(b==null || sleeping!=b.Day || StoreStation.GetDayCounter()!=b.Day) return;
            Reader.Close();
            b.LeaseClose(owner.IsPayingRent(),owner.rentValue,owner.temporaryRent);
            try { Economy.Audit(b); }
            catch(Exception e) { b.Issue(b.Id("audit")); Warn(e.ToString()); }
            b.Rate=rate.Value/100m;
            b.Close(sleeping,Economy.Cash,impair.Value);
            log.Log("CSA closed day="+sleeping+" cash="+b.Cash+" entries="+b.Journal.Count+
                " issues="+string.Join(",",b.Entries(sleeping,sleeping).Where(e=>e.Missing).Select(e=>e.Id)));
            sleeping=0;
        }
        static void Checkpoint()
        {
            // A save may arrive during a store transition before the init hook.
            // No retry or recovery flag from the departed owner may touch this slot.
            if(!PlayerStore.HasInstance || !ReferenceEquals(owner,PlayerStore.Instance)) return;
            if(fresh) Load(true);
            var b=Current;
            if(b==null) return;
            if(readOnly) { PreserveLimit(); return; }
            if(detachPending) DetachFuture();
            int actualDay=StoreStation.GetDayCounter();
            if(b.Day!=actualDay) { Blocked=true; Warn("Date mismatch, preserving previous checkpoint"); return; }
            try
            {
                b.Reconcile(Economy.Cash);
                string token=Storage.Encode(b,Write,Read);
                string previous=detachPending?"":ModHelper.GetModData(Id,Key,"");
                try
                {
                    ModHelper.SetModData(Id,Key,token);
                    if(ModHelper.GetModData(Id,Key,"")!=token) throw new InvalidOperationException("ModData readback");
                }
                catch
                {
                    if(string.IsNullOrEmpty(previous)) ModHelper.RemoveModData(Id,Key);
                    else ModHelper.SetModData(Id,Key,previous);
                    throw;
                }
                Blocked=detachPending=false;
                recoveryMark=null;
                ClearLimit(LimitKey);
                ClearLimit(BackupLimitKey);
                log.Log("CSA staged day="+b.Day+" cash="+b.Cash+" entries="+b.Journal.Count+" checkpoint="+token.Length);
            }
            catch(Exception ex) { Blocked=true; Warn("Save not staged: "+ex); }
        }
        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.InitialSave))]
        static class NewRun { static void Prefix() => Safe(()=>Begin(null)); }
        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.BeginDay))]
        static class BeforeDay { static void Prefix() => Safe(CloseDay); }
        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.SaveGame))]
        static class BeforeSave { static void Prefix() => Safe(Checkpoint); }
    }
}
