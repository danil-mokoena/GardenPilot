using System.Globalization;

namespace GardenPilot.Core;

// Portuguese source strings are stable translation keys, like gettext's msgid (same scheme as FatePilot).
public static class L
{
    public static IReadOnlyDictionary<string, string> Catalog { get; set; } = new Dictionary<string, string>();
    public static IReadOnlyDictionary<string, string> English { get; set; } = new Dictionary<string, string>();
    public static string T(string key, params object?[] args)
    {
        var template = Catalog.GetValueOrDefault(key) ?? English.GetValueOrDefault(key) ?? key;
        return args.Length == 0 ? template : string.Format(CultureInfo.CurrentCulture, template, args);
    }
}
