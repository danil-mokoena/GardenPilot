using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Text.RegularExpressions;

// Regression checks complement manual review; they are not a sandbox or a proof of absence.
// Same policy as FatePilot: game actions are allowed (garden care), but no network, no telemetry,
// no file access, no browser links, no native code and no account identifiers.
internal static class PrivacyAudit
{
    private static void Require(bool valid, string message) { if (!valid) throw new Exception(message); }

    public static void Source(string sourceRoot)
    {
        var files = Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Split(Path.DirectorySeparatorChar).Any(x => x is "obj" or "bin"));
        foreach (var path in files)
        {
            var source = File.ReadAllText(path);
            Require(!Regex.IsMatch(source, @"\b(HttpClient|WebClient|WebRequest|Socket|TcpClient|UdpClient|ProcessStartInfo|DllImport|LibraryImport|NativeLibrary|RegistryKey|OpenLink)\b|\bProcess\s*\.|Assembly\s*\.\s*Load|SendChat|SendMessage|ContentId|AccountId|File\.|Directory\."), "Unreviewed sensitive API: " + path);
            Require(!Regex.IsMatch(source, "https?://"), "Unexpected runtime endpoint: " + path);
        }
    }

    public static void Binary(string directory)
    {
        foreach (var name in new[] { "GardenPilot.dll", "GardenPilot.Core.dll" })
        {
            using var input = File.OpenRead(Path.Combine(directory, name));
            using var pe = new PEReader(input);
            var md = pe.GetMetadataReader();
            foreach (var type in md.TypeReferences.Select(h => md.GetTypeReference(h)).Select(t => md.GetString(t.Namespace) + "." + md.GetString(t.Name)))
                Require(!type.StartsWith("System.Net.") && !type.StartsWith("System.Reflection.Emit.") && !type.StartsWith("System.IO.File")
                    && type is not ("System.Diagnostics.Process" or "System.Diagnostics.ProcessStartInfo" or "System.Runtime.InteropServices.NativeLibrary")
                    && !type.StartsWith("Microsoft.Win32.Registry"), "Unexpected binary capability: " + type);
            foreach (var method in md.MethodDefinitions.Select(h => md.GetMethodDefinition(h)))
                Require(!method.Attributes.HasFlag(MethodAttributes.PinvokeImpl), "Plugin declares a native import");
            foreach (var handle in md.MemberReferences)
            {
                var member = md.GetMemberReference(handle);
                var method = md.GetString(member.Name);
                if (member.Parent.Kind != HandleKind.TypeReference) continue;
                var owner = md.GetTypeReference((TypeReferenceHandle)member.Parent);
                var type = md.GetString(owner.Namespace) + "." + md.GetString(owner.Name);
                Require(!(type == "System.Reflection.Assembly" && method.StartsWith("Load")), "Dynamic assembly loading");
                Require(method is not ("get_ContentId" or "get_LocalContentId" or "get_AccountId"), "Account identifier reading");
            }
            var references = md.AssemblyReferences.Select(h => md.GetString(md.GetAssemblyReference(h).Name)).ToArray();
            foreach (var reference in references)
                Require(reference.StartsWith("System.") || reference is "System" or "Dalamud" or "Dalamud.Bindings.ImGui" or "FFXIVClientStructs" or "InteropGenerator.Runtime" or "Lumina" or "Lumina.Excel" or "GardenPilot.Core", "Unreviewed dependency: " + reference);
            Console.WriteLine(name + " references: " + string.Join(", ", references));
            if (name != "GardenPilot.dll") continue;
            var resources = md.ManifestResources.Select(h => md.GetString(md.GetManifestResource(h).Name)).ToHashSet();
            foreach (var code in new[] { "en", "ja", "de", "fr", "pt-BR", "es" })
                Require(resources.Contains("GardenPilot.Localization." + code + ".json"), "Missing embedded language: " + code);
            Require(resources.Contains("GardenPilot.Assets.logo.png"), "Logo must be bundled locally");
        }
    }

    // Every L.T key must exist in pt-BR (source) and en.
    public static void LocalizationCoverage(string localizationRoot, string sourceRoot)
    {
        foreach (var code in new[] { "pt-BR", "en", "ja", "de", "fr", "es" })
        {
            var catalog = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(localizationRoot, code + ".json")))!;
            foreach (var path in Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)))
                foreach (Match match in Regex.Matches(File.ReadAllText(path), "L\\.T\\(\"((?:[^\"\\\\]|\\\\.)*)\""))
                    Require(catalog.ContainsKey(Regex.Unescape(match.Groups[1].Value)), $"Missing {code} translation key: " + match.Groups[1].Value);
        }
    }
}
