using System;
using System.Collections.Generic;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

namespace UnityEngine.Localization
{
    sealed class Locale
    {
        public Locale(string code) { Code=code; }
        public Locale Identifier => this;
        public string Code { get; }
        public readonly StringTable Table=new StringTable();
        public readonly StringTable UI=new StringTable();
        public readonly StringTable Mechanic=new StringTable();
    }
}

namespace UnityEngine.Localization.Tables
{
    sealed class StringTableEntry
    {
        public bool IsSmart;
        public string LocalizedValue;
    }

    sealed class StringTable
    {
        readonly Dictionary<string,StringTableEntry> names=new Dictionary<string,StringTableEntry>();
        public int Queries;
        public static implicit operator bool(StringTable t) => t!=null;
        public void Add(string key,string name,bool smart=false) =>
            names[key]=new StringTableEntry{LocalizedValue=name,IsSmart=smart};
        public StringTableEntry GetEntry(string key)
        {
            Queries++;
            return names.TryGetValue(key,out var entry)?entry:null;
        }
    }
}

namespace UnityEngine.Localization.Settings
{
    sealed class LocalizationSettings
    {
        public static readonly LocalizationSettings StringDatabase=new LocalizationSettings();
        public static readonly LocalizationSettings AvailableLocales=new LocalizationSettings();
        public readonly List<Locale> Locales=new List<Locale>();
        public bool Offline;
        public StringTable GetTable(string key,Locale locale) =>
            Offline || (key!="Item" && key!="UI" && key!="Mechanic")?throw new Exception("Missing table"):
                key=="UI"?locale.UI:key=="Mechanic"?locale.Mechanic:locale.Table;
    }
}

static partial class ModHelper
{
    public static Locale Selected;
    public static string English,Chinese;
    public static Locale GetCurrentLocale() => Selected;
    public static string ReadModFileText(string id,string path) => path.EndsWith("/zh.csv")?Chinese:English;
    public static string GetLocalized(string id,string key,params object[] args)
    {
        if(!Localize) return key;
        string value=ProbablyAccountant.L.Lookup(Selected.Code,key)??key;
        return args.Length==0?value:string.Format(System.Globalization.CultureInfo.InvariantCulture,value,args);
    }
}

sealed class GameItem { }
static class DirectoryMaster
{
    public static string ModdedId;
    public static int Invocations;
    public static Func<T> GetFactory<T>(string id)
    {
        if(id!=ModdedId) return null;
        return ()=>{ Invocations++; throw new Exception("Unexpected item creation"); };
    }
}

sealed class LoadedMod
{
    public bool IsEnabled=true;
    public readonly Dictionary<string,Dictionary<string,string>> Localization=
        new Dictionary<string,Dictionary<string,string>>();
}

static class ModSourceHelper
{
    public static readonly LoadedMod Owner=new LoadedMod();
    public static LoadedMod FindModByDelegate(Delegate factory) => factory==null?null:Owner;
}

sealed class SoldItem
{
    public string itemId,itemName;
    public int itemUniqueId;
}

sealed class PlayerStore
{
    public static bool HasInstance;
    static readonly PlayerStore Store=new PlayerStore();
    public static int Reads;
    public static PlayerStore Instance { get { Reads++; return Store; } }
    public readonly List<SoldItem> soldItemsTracker=new List<SoldItem>();
    public readonly Dictionary<string,string> itemDisplayNameCache=new Dictionary<string,string>();
}

namespace ProbablyAccountant
{
    static class Main
    {
        public static int Warnings;
        public const bool Impair=false;
        public const decimal Rate=0;
        public static void Warn(string message) => Warnings++;
    }
}
