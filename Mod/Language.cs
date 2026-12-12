using System;
using System.Collections.Generic;
using System.Globalization;

namespace ProbablyAccountant
{
    internal static class L
    {
        public const string Id = "probably_accountant";
        public static string Language = "Auto";
        static readonly Dictionary<string, Dictionary<string,string>> Cache = new Dictionary<string, Dictionary<string,string>>();
        public static string T(string key, params object[] args)
        {
            if (Language == "Auto") return ModHelper.GetLocalized(Id, key, args);
            string code = Language == "简体中文" ? "zh" : "en";
            if (!Cache.TryGetValue(code, out var table))
            {
                table = new Dictionary<string,string>();
                foreach (var line in ModHelper.ReadModFileText(Id, "Localization/" + code + ".csv").Split('\n'))
                {
                    int i = line.IndexOf(',');
                    if (i > 0) table[line.Substring(0,i).TrimStart('\uFEFF')] = line.Substring(i+1).TrimEnd('\r').Replace("\\n","\n");
                }
                Cache[code] = table;
            }
            if (!table.TryGetValue(key, out string value)) return ModHelper.GetLocalized(Id, key, args);
            if (args.Length==0 && value.IndexOf('{')<0 && value.IndexOf('}')<0) return value;
            return string.Format(CultureInfo.InvariantCulture, value, args);
        }
    }
}
