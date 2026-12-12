using System;
using HarmonyLib;
using UnityEngine;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    public sealed class Main : IMod
    {
        static ModLog log;
        public static int ClosedDay=>Math.Max(0,StoreStation.GetDayCounter()-1);
        public static bool Desktop;
        static string Window => Id + ".probe";
        public static void Warn(string s) => log.Warning(s);
        public static void Trace(string s)
        {
            var p = PlayerStore.Instance;
            log.Log("P0 " + s + " | day=" + StoreStation.GetDayCounter() + " cash=" + p?.playerCash +
                    " slot=" + p?.saveSlotId + " checkpoint=" + ModHelper.GetModData(Id,"probe","-"));
        }
        public void Init(ModManifest manifest) { log = new ModLog(manifest); }
        static void Sleep() => Trace("SleepEarly");
        static void Sleeping() => Trace("SleepLate");
        static void Service() => Trace("ServiceEarly");
        static void ServiceDone() => Trace("ServiceLate");
        static void Closed() => Trace("ShutterClosed");
        static void Waking() => Trace("WakeEarly");
        static void Awake() => Trace("WakeLate");
        static void Load() { Trace("LoadLate"); Mount(); }
        static void Mount() => ModHelper.Delay(Id, .5f, () => { Entrances.Mount(); Trace("mounted"); });
        public void OnEnable()
        {
            ModHook.OnGameLoadedLate += Load;
            ModHook.OnShutterClosedLate += Closed;
            ModHook.OnGoingSleepEarly += Sleep;
            ModHook.OnGoingSleepLate += Sleeping;
            ModHook.OnHandlingNightlyServicesEarly += Service;
            ModHook.OnHandlingNightlyServicesLate += ServiceDone;
            ModHook.OnWakingUpEarly += Waking;
            ModHook.OnWakingUpLate += Awake;
            log.Log("P0 enabled " + ModHelper.GetGameVersion());
        }
        public void OnDisable()
        {
            ModHook.OnGameLoadedLate -= Load;
            ModHook.OnShutterClosedLate -= Closed;
            ModHook.OnGoingSleepEarly -= Sleep;
            ModHook.OnGoingSleepLate -= Sleeping;
            ModHook.OnHandlingNightlyServicesEarly -= Service;
            ModHook.OnHandlingNightlyServicesLate -= ServiceDone;
            ModHook.OnWakingUpEarly -= Waking;
            ModHook.OnWakingUpLate -= Awake;
            Entrances.Clear();
        }
        public static void Open(bool reports)
        {
            Trace("click " + (Desktop ? "desktop " : "calendar ") + reports);
            CustomUIManager.Window(Window,T(reports?"reports":"daily"),CustomUIManager.LAYER_PAPER)
                .SetSize(520,270).AddHeader(T("title"))
                .AddLabel(T("probe",StoreStation.GetDayCounter(),PlayerStore.Instance.playerCash,ModHelper.GetModData(Id,"probe",T("none"))))
                .AddButton(T("mode")+" → "+T(Desktop?"calendar":"desktop"), () => {
                    CustomUIManager.Instance.CloseWindow(Window); Desktop=!Desktop; Mount(); })
                .AddButton(T("language"), () => { Language = Language=="English"?"简体中文":"English"; Mount(); Open(reports); })
                .AddButton(T("close"), () => CustomUIManager.Instance.CloseWindow(Window)).Show();
        }
        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.SaveGame))]
        static class Checkpoint
        {
            static void Prefix()
            {
                try { Trace("SavePrefix"); ModHelper.SetModData(Id,"probe", StoreStation.GetDayCounter()+"/"+PlayerStore.Instance.playerCash); }
                catch(Exception e) { Warn(e.ToString()); }
            }
            static void Postfix() { Trace("SaveReturned"); }
        }
        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.InitialSave))]
        static class NewGame
        {
            static void Postfix() { Trace("InitialSave"); Mount(); }
        }
        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.BeginDay))]
        static class Dawn
        {
            static void Prefix() => Trace("BeforeBeginDay");
            static void Postfix() => Trace("AfterBeginDay");
        }
        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnServicePaid))]
        static class Payment
        {
            static void Postfix(string serviceId, int cost) => Trace("Paid " + serviceId + " " + cost);
        }
    }
}
