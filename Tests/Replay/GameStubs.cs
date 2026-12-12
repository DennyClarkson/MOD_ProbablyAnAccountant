// Isolated test doubles for Mod/Main.cs. No game assemblies, scenes, save
// folders or user configuration are loaded by this executable.
using System;
using System.Collections.Generic;

namespace HarmonyLib
{
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch(Type type, string method) { }
    }
}

namespace UnityEngine.SceneManagement
{
    public struct Scene { }
    public static class SceneManager { public static Action<Scene> sceneUnloaded; }
}

namespace ProbablyAccountant
{
    public interface IMod { }
    public class ModManifest { }
    public class ModConfig
    {
        public ConfigEntry<T> Define<T>(string key, T value, string group, Func<string> desc,
            int min = 0, int max = 0, string[] choices = null) => new ConfigEntry<T> { Value = value, Config = this };
        public static int Saves;
        public void Save() { Saves++; }
    }
    public class ConfigEntry<T>
    {
        public ModConfig Config;
        public T Value;
        public Action<T> OnChanged;
        public void Set(T value)
        {
            if (EqualityComparer<T>.Default.Equals(value, Value)) return;
            Value = value;
            OnChanged?.Invoke(value);
            Config?.Save();
        }
    }
    public class ModLog
    {
        public ModLog(ModManifest manifest) { }
        public void Log(string message) { }
        public void Warning(string message) { LastWarning = message; }
        internal static string LastWarning;
    }
    public static class L
    {
        public const string Id = "probably_accountant";
        public static string Language;
        public static string T(string key) => key;
    }
    public class PlayerStore
    {
        public static PlayerStore Instance;
        public static bool HasInstance => Instance != null;
        public int rentValue, temporaryRent, saveSlotId;
        public string runID;
        public bool IsPayingRent() => false;
        public void InitialSave() { }
        public void SaveGame() { }
        public void BeginDay() { }
        public Dictionary<string,string> modData = new Dictionary<string,string>();
        // Fixtures use local keys while the native backing dictionary is namespaced.
        public Dictionary<string,string> ModData()
        {
            var physical=new Dictionary<string,string>();
            foreach(var pair in modData) physical[L.Id+":"+pair.Key]=pair.Value;
            return physical;
        }
    }
    public static class ModHelper
    {
        public static string Version = "1.0.1.5";
        public static string GetGameVersion() => Version;
        public static ModConfig GetConfig(string id) => new ModConfig();
        public static readonly Dictionary<string,byte[]> Files = new Dictionary<string,byte[]>();
        public static readonly HashSet<string> DropKeys = new HashSet<string>();
        public static bool DropWrites, DropRemovals, ThrowAfterLedgerWrite;
        public static string ThrowOnRemove, ThrowGet, HiddenKey;
        public static bool ThrowGetOnce;
        public static Action OnWrite, OnSet;
        public static byte[] ReadModDataFileBytes(string id, string key) =>
            Files.TryGetValue(key, out var bytes) ? (byte[])bytes.Clone() : null;
        public static void WriteModDataFileBytes(string id, string key, byte[] bytes)
        {
            OnWrite?.Invoke();
            if (!DropWrites) Files[key] = (byte[])bytes.Clone();
        }
        public static bool RemoveModData(string id, string key)
        {
            if (key == ThrowOnRemove) throw new InvalidOperationException("Interrupted removal");
            return !DropRemovals && PlayerStore.Instance.modData.Remove(key);
        }
        public static void SetModData(string id, string key, string value)
        {
            if (DropKeys.Contains(key)) return;
            PlayerStore.Instance.modData[key] = value;
            OnSet?.Invoke();
            if (key == "ledger" && ThrowAfterLedgerWrite)
            {
                ThrowAfterLedgerWrite = false;
                throw new InvalidOperationException("Interrupted ledger update");
            }
        }
        public static string GetModData(string id, string key, string fallback)
        {
            if (key == HiddenKey) return fallback;
            if (key == ThrowGet)
            {
                if (ThrowGetOnce) { ThrowGet = null; ThrowGetOnce = false; }
                throw new InvalidOperationException("Interrupted dictionary read");
            }
            return PlayerStore.Instance.modData.TryGetValue(key, out var value) ? value : fallback;
        }
        public static void Delay(string id, float time, Action action) { }
    }
    public static class StoreStation
    {
        public static int Day;
        public static int GetDayCounter() => Day;
    }
    public static class ModHook
    {
        public static Action OnGameLoadedInit, OnGameLoadedLate, OnGoingSleepEarly, OnWakingUpLate;
        public static Action<string> OnNewGameStarted;
    }
    internal static class Reader
    {
        public static void Open(bool reports) { }
        public static void Clear() { }
        public static bool FailClose;
        public static void Close()
        {
            if (FailClose) throw new InvalidOperationException("Interrupted window close");
        }
    }
    internal static class Entrances
    {
        public static int Mounts;
        public static void Mount() { Mounts++; }
        public static void Clear() { }
    }
    internal static class Economy
    {
        public static int Cash = 100;
        public static void Reset() { }
        public static void Import(Book book) { }
        public static void Resume(Book book) { }
        public static void Audit(Book book) { }
    }
}
