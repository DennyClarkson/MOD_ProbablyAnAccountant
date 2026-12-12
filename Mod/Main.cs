using System;
using System.Linq;
using HarmonyLib;
using UnityEngine.SceneManagement;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    public sealed class Main : IMod
    {
        const string Key="ledger", LimitKey="ledger_limit";
        static string recoveryMark;
        static ModLog log;
        static ModConfig config;
        static ConfigEntry<bool> desk,impair;
        static ConfigEntry<int> rate;
        static ConfigEntry<string> language;
        static PlayerStore owner;
        static Book book;
        static int sleeping;
        static bool fresh,readOnly,detachPending;
        internal static bool Blocked { get; private set; }
        internal static int ClosedDay => Current?.LastClose(Current.Day-1)?.Seal.Day??0;
        internal static bool Desktop => desk.Value;
        internal static Book Current => book!=null && PlayerStore.HasInstance && ReferenceEquals(owner,PlayerStore.Instance)?book:null;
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
        static void Begin(string _) { Reset(); fresh=true; }
        static void Sleep() => sleeping=StoreStation.GetDayCounter();
        static void Wake() => log.Log("CSA wake "+StoreStation.GetDayCounter()+" / "+Economy.Cash);
        static void Mount()
        {
            var active=book;
            ModHelper.Delay(Id,.2f,()=>{ if(Current!=null && ReferenceEquals(active,Current)) Entrances.Mount(); });
        }
        static byte[] Read(string key) => ModHelper.ReadModDataFileBytes(Id,key);
        static void Write(string key,byte[] bytes) => ModHelper.WriteModDataFileBytes(Id,key,bytes);
        static void PreserveLimit()
        {
            if(string.IsNullOrEmpty(recoveryMark)) return;
            try
            {
                ModHelper.SetModData(Id,LimitKey,recoveryMark);
                if(ModHelper.GetModData(Id,LimitKey,"")!=recoveryMark) Warn("Checkpoint recovery limit was not staged");
            }
            catch(Exception ex) { Warn("Checkpoint recovery limit: "+ex.Message); }
        }
        static void DetachFuture()
        {
            // Clear the in-memory key before any import or file write can fail.
            detachPending=true;
            try
            {
                ModHelper.RemoveModData(Id,Key);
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
            string run=string.IsNullOrEmpty(store.runID)?"slot:"+store.saveSlotId:store.runID;
            string token=initial?"":ModHelper.GetModData(Id,Key,"");
            Book next=null;
            if(!string.IsNullOrEmpty(token))
            {
                int eligible=0;
                string mark=ModHelper.GetModData(Id,LimitKey,"");
                try {
                    eligible=Storage.RecoveryDay(token,mark,day);
                    next=Storage.RestoreForDay(token,run,eligible,Read,DetachFuture);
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
                    recoveryMark=eligible>0?Storage.RecoveryMark(token,eligible):mark;
                    PreserveLimit();
                    Warn("Unreadable checkpoint: "+ex.Message);
                }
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
            owner=store; book=next; fresh=false; sleeping=0;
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
            if(readOnly) { PreserveLimit(); return; }
            if(detachPending) DetachFuture();
            if(fresh) Load(true);
            var b=Current;
            if(b==null) return;
            int actualDay=StoreStation.GetDayCounter();
            if(b.Day!=actualDay) { Blocked=true; Warn("Date mismatch, preserving previous checkpoint"); return; }
            try
            {
                b.Reconcile(Economy.Cash);
                string token=Storage.Encode(b,Write,Read);
                string previous=detachPending?"":ModHelper.GetModData(Id,Key,"");
                ModHelper.SetModData(Id,Key,token);
                if(ModHelper.GetModData(Id,Key,"")!=token)
                {
                    if(previous.Length==0) ModHelper.RemoveModData(Id,Key);
                    else ModHelper.SetModData(Id,Key,previous);
                    throw new InvalidOperationException("ModData readback");
                }
                Blocked=detachPending=false;
                recoveryMark=null;
                if(!string.IsNullOrEmpty(ModHelper.GetModData(Id,LimitKey,""))) ModHelper.RemoveModData(Id,LimitKey);
                log.Log("CSA staged day="+b.Day+" cash="+b.Cash+" entries="+b.Journal.Count+" checkpoint="+token.Length);
            }
            catch(Exception ex) { Blocked=true; Warn("Save not staged: "+ex); }
        }
        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.InitialSave))]
        static class NewRun { static void Prefix() { Safe(Reset); fresh=true; } }
        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.BeginDay))]
        static class BeforeDay { static void Prefix() => Safe(CloseDay); }
        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.SaveGame))]
        static class BeforeSave { static void Prefix() => Safe(Checkpoint); }
    }
}
