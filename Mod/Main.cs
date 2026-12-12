using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine.SceneManagement;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    public sealed class Main : IMod
    {
        const string Key="ledger", LimitKey="ledger_limit", BackupLimitKey="ledger_limit_backup";
        static Attachment attached;
        static ModLog log;
        static ConfigEntry<bool> desk,impair,largePrint;
        static ConfigEntry<int> rate;
        static ConfigEntry<string> language;
        static PlayerStore owner;
        static Book book;
        static int sleeping;
        static bool fresh,readOnly,detachPending;
        internal static bool Blocked { get; private set; }
        internal static int ClosedDay => Current?.LastClose(Current.Day-1)?.Seal.Day??0;
        internal static bool Desktop => desk.Value;
        static string RunFor(PlayerStore store) => string.IsNullOrEmpty(store.runID)?"slot:"+store.saveSlotId:store.runID;
        internal static Book Current => book!=null && attached.Active ? book : null;
        internal static bool Impair => impair.Value;
        internal static bool LargePrint => largePrint.Value;
        internal const int DefaultRate=12, MinRate=1, MaxRate=60;
        internal static int Rate => rate.Value;
        internal static void Warn(string message) => log.Warning(message);
        internal static void Open(bool reports) => Safe(()=>Reader.Open(reports));

        public void Init(ModManifest manifest)
        {
            log=new ModLog(manifest);
            var config=ModHelper.GetConfig(Id);
            language=config.Define("language","Auto","CSA",()=>T("language"),choices:new[]{"Auto","简体中文","English"});
            desk=config.Define("desk",false,"CSA",()=>T("desktop"));
            largePrint=config.Define("large_print",true,"CSA",()=>T("largePrint"));
            impair=config.Define("impair",false,"CSA",()=>T("impair"));
            rate=config.Define("monthly_rate",DefaultRate,"DCF",()=>T("rate"),MinRate,MaxRate);
            Language=language.Value;
        }
        static void SetLanguage(string value) => Language=value;
        // In 1.0.1.5 ConfigEntry.Set applies the value, notifies listeners
        // and saves the owning config. An extra Save repeats the disk write.
        internal static void ChooseLanguage(string value)
        {
            if(value==language.Value || value!="Auto" && value!="简体中文" && value!="English") return;
            language.Set(value);
            // Desk labels are read on hover. Only the calendar prints them in advance.
            if(!Desktop) Entrances.Mount();
        }
        internal static void ChooseEntrance(bool desktop)
        {
            if(Desktop==desktop) return;
            desk.Set(desktop);
            Entrances.Mount();
        }
        internal static void ChooseImpairment(bool enabled)
        {
            if(Impair==enabled) return;
            impair.Set(enabled);
        }
        internal static void ChooseRate(int percent)
        {
            if(percent<MinRate || percent>MaxRate || percent==Rate) return;
            rate.Set(percent);
        }
        internal static void TogglePrint() => largePrint.Set(!largePrint.Value);
        public void OnEnable()
        {
            Language=language.Value;
            language.OnChanged+=SetLanguage;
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
            owner=null; book=null; sleeping=0; fresh=false; attached=null; Blocked=readOnly=detachPending=false;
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
        // A slot and run can contain multiple saves for the same day. Keep
        // the exact keys we observed, including absence, across save retries.
        // Only load/save paths query ModData. Current is used every frame.
        sealed class Attachment
        {
            static readonly string Missing=new string('\0',1);
            readonly PlayerStore store;
            readonly int slot;
            readonly string run;
            readonly Dictionary<string,string> seen=new Dictionary<string,string>();
            string pendingKey,pendingValue;
            internal int RecoveryDay;
            bool conflict;
            internal bool Active => !conflict && attached==this && PlayerStore.HasInstance &&
                ReferenceEquals(store,PlayerStore.Instance) && store.saveSlotId==slot && RunFor(store)==run;
            internal bool InvalidLimit { get; private set; }
            internal bool HasLimits => seen[LimitKey]!=null || seen[BackupLimitKey]!=null;
            internal bool TokenObserved => seen.ContainsKey(Key);
            internal string Token => seen.TryGetValue(Key,out var value)?value:null;
            internal Attachment(PlayerStore player)
            {
                store=player; slot=player.saveSlotId; run=RunFor(player);
            }
            void Check(bool unchanged=true)
            {
                if(unchanged && Active) return;
                conflict=true;
                if(attached==this) Blocked=true;
                throw new InvalidOperationException("Checkpoint or owner changed. Reload before saving the ledger.");
            }
            internal string Observe(string key)
            {
                Check();
                var raw=ModHelper.GetModData(Id,key,Missing);
                // A patched getter can silently return its fallback for an
                // existing checkpoint or cutoff. Treat disagreement as a read
                // failure, never as permission to create a new opening.
                if(ModHelper.GetGameVersion()=="1.0.1.5" && store.modData!=null)
                {
                    bool present=store.ModData().TryGetValue(Id+":"+key,out var stored);
                    if(present ? ReferenceEquals(raw,Missing) || raw!=stored : !ReferenceEquals(raw,Missing))
                        throw new InvalidOperationException("Inconsistent ModData read: "+key);
                }
                // A present null limit, like an empty one, is corrupt.
                string value=ReferenceEquals(raw,Missing)?null:raw??"";
                Check(!seen.TryGetValue(key,out var prior) || prior==value ||
                    pendingKey==key && pendingValue==value);
                if(pendingKey==key) pendingKey=null;
                return seen[key]=value;
            }
            // On this build the public PlayerStore dictionary is the backing
            // store for ModHelper. If both helper reads throw, pin only the
            // existing token in our namespace. This is never a way to load,
            // replace, or detach a ledger whose official read failed.
            internal bool IdentifyForLimit()
            {
                Check();
                if(ModHelper.GetGameVersion()!="1.0.1.5" || store.modData==null ||
                    !store.ModData().TryGetValue(Id+":"+Key,out var value) || string.IsNullOrEmpty(value))
                    return false;
                Check(!TokenObserved || Token==value);
                seen[Key]=value;
                return true;
            }
            internal void Verify()
            {
                Observe(LimitKey);
                Observe(BackupLimitKey);
                Observe(Key);
            }
            internal int LimitedDay(string key,int day)
            {
                string mark=Observe(key);
                try
                {
                    if(mark=="") throw new InvalidOperationException("Empty checkpoint recovery limit");
                    return Storage.RecoveryDay(Token??"",mark,day);
                }
                catch { InvalidLimit=true; throw; }
            }
            internal bool Change(string key,string value,bool stagingLimit=false)
            {
                // A failing limit read must still allow the other key to
                // protect the same token. Publishing and cleanup require all three.
                if(stagingLimit)
                {
                    string other=key==LimitKey?BackupLimitKey:LimitKey;
                    if(seen.ContainsKey(other))
                    {
                        try { Observe(other); }
                        catch(Exception ex) when(Active) { Warn(other+": "+ex.Message); }
                    }
                    Observe(key);
                    try { Observe(Key); }
                    catch when(Active && TokenObserved)
                    {
                        if(!IdentifyForLimit()) throw;
                    }
                }
                else Verify();
                if(seen[key]==value) return true;
                // A setter may throw after writing, or its readback may fail.
                // Accept only the previous value or the exact attempted value.
                pendingKey=key; pendingValue=value;
                if(value==null) ModHelper.RemoveModData(Id,key);
                else ModHelper.SetModData(Id,key,value);
                return Observe(key)==value;
            }
        }
        static bool StageLimit(Attachment keys,string key)
        {
            try
            {
                keys.RecoveryDay=keys.LimitedDay(key,keys.RecoveryDay);
                return keys.Change(key,Storage.RecoveryMark(keys.Token,keys.RecoveryDay),true);
            }
            catch(Exception ex) { Warn(key+": "+ex.Message); }
            return false;
        }
        static void PreserveLimit(Attachment keys)
        {
            // An unreadable pointer must remain intact. Retry the primary key
            // on every save even when a fallback was staged on a prior attempt.
            if(keys.RecoveryDay==0 || keys.InvalidLimit || string.IsNullOrEmpty(keys.Token)) return;
            if(StageLimit(keys,LimitKey) || keys.InvalidLimit || !keys.Active) return;
            if(StageLimit(keys,BackupLimitKey)) Warn("Checkpoint recovery limit staged in backup key");
            else Warn("Cannot persist checkpoint recovery limit. A future branch may return after reload. Restore a paired backup.");
        }
        static void ClearLimit(Attachment keys,string key)
        {
            // The new pointer has already been verified. A leftover limit for
            // another token is harmless and can be removed on the next save.
            try
            {
                if(!keys.Change(key,null)) Warn("Recovery limit cleanup pending: "+key);
            }
            catch(Exception ex) { Warn("Recovery limit cleanup pending: "+key+" "+ex.Message); }
        }
        static void DetachFuture(Attachment keys)
        {
            // Keep the original cutoff until a replacement token is verified.
            // Removal and every later file or dictionary write can fail.
            detachPending=true;
            PreserveLimit(keys);
            try { keys.Change(Key,null); }
            catch(Exception ex) { Warn("Unable to remove future checkpoint: "+ex.Message); }
            try
            {
                if(!string.IsNullOrEmpty(keys.Observe(Key))) keys.Change(Key,"");
                detachPending=!string.IsNullOrEmpty(keys.Observe(Key));
                if(detachPending) Warn("Future checkpoint still attached, retrying on save");
            }
            catch(Exception ex) { Warn("Unable to detach future checkpoint: "+ex.Message); }
        }
        static void Loaded() => Safe(()=>Load(false));
        static void Load(bool initial)
        {
            int day=StoreStation.GetDayCounter();
            if(day<1) return;
            var store=PlayerStore.Instance;
            string run=RunFor(store);
            var keys=attached=new Attachment(store);
            Book next=null;
            int eligible=day;
            try
            {
                // A token first observed on a later save might belong to
                // another branch. Only acquire its identity during this load.
                try { keys.Observe(Key); }
                catch { keys.Observe(Key); }
                string token=keys.Token;
                eligible=keys.LimitedDay(LimitKey,eligible);
                eligible=keys.LimitedDay(BackupLimitKey,eligible);
                if(!string.IsNullOrEmpty(token))
                {
                    if(initial) throw new InvalidOperationException("Unexpected checkpoint in initial save");
                    next=Storage.RestoreForDay(token,run,eligible,Read,()=>{
                        keys.Verify();
                        keys.RecoveryDay=eligible;
                        DetachFuture(keys);
                    });
                    keys.Verify();
                    if(next==null)
                    {
                        Blocked=true;
                        Warn("Checkpoint ahead of game, restarting ledger at day "+day);
                    }
                }
                else
                {
                    keys.Observe(Key);
                    if(keys.HasLimits)
                    {
                        Blocked=true;
                        Warn("No checkpoint attached after recovery, restarting ledger at day "+day);
                    }
                }
            }
            catch(Exception ex)
            {
                if(attached!=keys) return;
                next=null; readOnly=Blocked=true;
                // Even if one of the two limit reads failed, the first failed
                // day still bounds this exact token. Never replace a bad limit.
                keys.RecoveryDay=initial?0:eligible;
                if(!initial && !keys.TokenObserved && keys.Active)
                {
                    try { keys.IdentifyForLimit(); }
                    catch(Exception idError) { Warn("Recovery identity unavailable: "+idError.Message); }
                }
                PreserveLimit(keys);
                Warn("Unreadable checkpoint: "+ex.Message);
                if(!keys.TokenObserved) Warn("Unable to verify checkpoint identity or persist a cutoff. Restore a paired backup.");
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
                " lots="+book.Lots.Count+" checkpoint="+(keys.Token?.Length??0));
            Mount();
        }
        static void CloseDay()
        {
            var b=Current;
            if(b==null || sleeping!=b.Day || StoreStation.GetDayCounter()!=b.Day) return;
            Safe(Reader.Close);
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
            var keys=attached;
            if(b==null) return;
            if(readOnly) { PreserveLimit(keys); return; }
            if(detachPending) DetachFuture(keys);
            int actualDay=StoreStation.GetDayCounter();
            if(b.Day!=actualDay) { Blocked=true; Warn("Date mismatch, preserving previous checkpoint"); return; }
            try
            {
                keys.Verify();
                b.Reconcile(Economy.Cash);
                int entries=b.Journal.Count;
                string token=Storage.Encode(b,Write,Read);
                // Reentrant postings can make the root count disagree with
                // the last chunk already written. Keep the old token for retry.
                if(b!=Current || b.Day!=StoreStation.GetDayCounter() || b.Journal.Count!=entries)
                    throw new InvalidOperationException("Book changed during save");
                string previous=detachPending?null:keys.Token;
                try
                {
                    if(!keys.Change(Key,token)) throw new InvalidOperationException("ModData readback");
                }
                catch
                {
                    // Never roll back over a third party's replacement.
                    if(keys.Observe(Key)==token) keys.Change(Key,previous);
                    throw;
                }
                keys.Verify();
                Blocked=detachPending=false;
                keys.RecoveryDay=0;
                if(keys.HasLimits)
                {
                    ClearLimit(keys,LimitKey);
                    ClearLimit(keys,BackupLimitKey);
                }
                log.Log("CSA staged day="+b.Day+" cash="+b.Cash+" entries="+b.Journal.Count+" checkpoint="+token.Length);
            }
            catch(Exception ex) { if(keys==attached) Blocked=true; Warn("Save not staged: "+ex); }
        }
        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.InitialSave))]
        static class NewRun { static void Prefix() => Safe(()=>Begin(null)); }
        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.BeginDay))]
        static class BeforeDay { static void Prefix() => Safe(CloseDay); }
        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.SaveGame))]
        static class BeforeSave { static void Prefix() => Safe(Checkpoint); }
    }
}
