using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Security.Cryptography;
using System.Diagnostics;
using Microsoft.Win32;

namespace SixPlayers {
internal static class Game {
    public const string Win = @"RaccoonGame\Binaries\Win64\";
    public const string RootExe = "RaccoonGame.exe", Ship = "RaccoonGame-Win64-Shipping.exe";
    public const string Target = "27465015", Manifest = "appmanifest_2870790.acf";
    public const string Mod = "DumpsterGangSixPlayers";
    public const string Ue = @"ue4ss\", Mods = Ue + @"Mods\", Folder = Mods + Mod + @"\";
    public const string Proxy = "dwmapi.dll", Core = Ue+"UE4SS.dll", Config = Ue+"UE4SS-settings.ini",
        License = Ue+"LICENSE", ListFile = Mods+"mods.txt", Marker = Folder+"enabled.txt", Script = Folder+@"Scripts\main.lua";
    public static readonly string[] Loader = { License, Config, Core, Proxy };
    public static readonly string[] Payload = { License, Config, Core, ListFile, Marker, Script, Proxy };
    public static readonly byte[] Empty = new byte[0];
    public static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    public static readonly Regex Limit = new Regex(@"(?m)^([ \t]*local[ \t]+MAX_PLAYERS[ \t]*=[ \t]*)(\d+)\b");
    public static string Hash(byte[] data) {
        if (data == null) return "-";
        using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(data)).Replace("-","").ToLowerInvariant();
    }
    public static void Require(bool ok, string message) { if(!ok) throw new InvalidDataException(message); }
    public static bool Equal(string a, string b) { return String.Equals(a,b,StringComparison.OrdinalIgnoreCase); }
    public static string Bin(string root) { return Path.Combine(root,Win); }
    public static string FromExe(string exe) {
        string d = Path.GetDirectoryName(Path.GetFullPath(exe));
        if (Equal(Path.GetFileName(exe),Ship) && d.EndsWith(@"\"+Win.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))
            return d.Substring(0,d.Length-Win.Length);
        return d;
    }
    static bool IsExe(string name) {
        if(!File.Exists(name)) return false;
        using(var f = File.OpenRead(name)) return f.ReadByte()==77 && f.ReadByte()==90;
    }
    public static void Validate(string root) {
        Require(!String.IsNullOrWhiteSpace(root) && Path.IsPathRooted(root) && !root.StartsWith(@"\\"),
                "Choose a local Steam installation of Dumpster Gang.");
        Require(IsExe(Path.Combine(root,RootExe)) && IsExe(Path.Combine(Bin(root),Ship)),
                "Choose RaccoonGame.exe in the Dumpster Gang folder. Both Windows game executables must be present.");
    }
    public static void Closed() {
        foreach(string name in new[]{"RaccoonGame","RaccoonGame-Win64-Shipping"}) {
            var processes = Process.GetProcessesByName(name);
            foreach (var item in processes) item.Dispose();
            Require(processes.Length == 0, "Close Dumpster Gang completely, then try again.");
        }
    }
    static string Field(string text, string key) {
        return Regex.Match(text,"\""+key+"\"\\s*\"([^\"\\r\\n]+)\"",RegexOptions.IgnoreCase).Groups[1].Value;
    }
    static string ReadText(string path) {
        try { if(File.Exists(path) && new FileInfo(path).Length < 4194304) return File.ReadAllText(path); }
        catch (IOException) {} catch(UnauthorizedAccessException) {}
        return "";
    }
    public static string Build(string root) {
        try {
            var parent = Directory.GetParent(root);
            if (parent == null || parent.Parent == null || !Equal(parent.Name,"common")) return "";
            string text = ReadText(Path.Combine(parent.Parent.FullName, Manifest));
            if(Field(text,"appid")=="2870790" && Equal(Field(text,"installdir"),Path.GetFileName(root))) {
                var b = Field(text,"buildid");
                if(Regex.IsMatch(b,@"^\d{1,12}$")) return b;
            }
        } catch(Exception) {}
        return "";
    }
    static IEnumerable<string> Libraries(string steam) {
        yield return steam;
        foreach(string file in new[]{@"steamapps\libraryfolders.vdf",@"config\libraryfolders.vdf"}) {
            foreach(Match m in Regex.Matches(ReadText(Path.Combine(steam,file)),
                "(?im)^\\s*\"(?:path|\\d+)\"\\s*\"([a-z]:[\\\\/][^\"\\r\\n]*)\"")) {
                yield return m.Groups[1].Value.Replace(@"\\",@"\");
            }
        }
    }
    public static List<string> Discover(IEnumerable<string> steamDirs) {
        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string parent in steamDirs) {
            if(String.IsNullOrWhiteSpace(parent) || !Regex.IsMatch(parent,@"^[a-zA-Z]:[\\/]")) continue;
            try {
                foreach(string lib in Libraries(parent)) {
                    if(!seen.Add(lib)) continue;
                    string apps = Path.Combine(lib,"steamapps");
                    string name = Field(ReadText(Path.Combine(apps,Manifest)),"installdir");
                    if(String.IsNullOrEmpty(name) || name=="." || name==".." || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0) name="Dumpster Gang";
                    var candidate = Path.GetFullPath(Path.Combine(apps,"common",name));
                    try { Validate(candidate); if(!found.Contains(candidate,StringComparer.OrdinalIgnoreCase)) found.Add(candidate); }
                    catch(Exception) {}
                }
            } catch(Exception) {}
        }
        return found.OrderByDescending(x=>Build(x)==Target).ToList();
    }
    public static List<string> Find() {
        var dirs = new List<string>();
        foreach (var key in new[]{@"HKEY_CURRENT_USER\Software\Valve\Steam",@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam",@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam"}) {
            try { dirs.Add(Registry.GetValue(key,key.StartsWith("HKEY_CURRENT")?"SteamPath":"InstallPath","") as string); }
            catch(Exception) {}
        }
        dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam"));
        try { foreach (DriveInfo d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed) {
            dirs.Add(d.Name+"SteamLibrary"); dirs.Add(d.Name+"Steam");
        }} catch (Exception) {}
        return Discover(dirs);
    }
}

internal sealed class Package {
    public const string Digest = "85eb428e19fbddb9a6c5b62fd1427b4f4aa033329c300e00b9ae6272b52ede59";
    public readonly Dictionary<string,byte[]> Files = new Dictionary<string,byte[]>();
    public static Package Load() {
        using(var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("SixPlayers.zip")) {
            Game.Require(s != null && s.Length == 8743069, "The built-in mod package is missing or incomplete. Download the installer again.");
            using (var m = new MemoryStream()) {
                s.CopyTo(m);
                return new Package(m.ToArray());
            }
        }
    }
    public Package(byte[] archive) {
        Game.Require(Game.Hash(archive)==Digest,"The built-in mod package failed verification. Download the installer again.");
        using(var zip = new ZipArchive(new MemoryStream(archive),ZipArchiveMode.Read)) {
            string sums;
            using(var reader = new StreamReader(zip.GetEntry("SHA256SUMS.txt").Open())) sums=reader.ReadToEnd();
            foreach(string name in Game.Payload) {
                string path = (Game.Win+name).Replace('\\','/');
                using (var s=zip.GetEntry(path).Open())
                using (var m=new MemoryStream()) {
                    s.CopyTo(m);
                    var bytes=m.ToArray();
                    Game.Require(sums.Split('\n').Any(x=>x.TrimEnd('\r') == Game.Hash(bytes)+"  "+path),"Package checksum mismatch for "+name+".");
                    Files[name]=bytes;
                }
            }
        }
    }
    public byte[] WithLimit(int count) {
        Game.Require(count>=1 && count<=999,"Invalid player count.");
        string source=Game.Utf8.GetString(Files[Game.Script]);
        Game.Require(Game.Limit.Matches(source).Count==1,"No unique player setting was found.");
        return Game.Utf8.GetBytes(Game.Limit.Replace(source,m=>m.Groups[1].Value+count));
    }
    public static int GetLimit(byte[] script) {
        if(script!=null) {
            int n;
            if(int.TryParse(Game.Limit.Match(Encoding.UTF8.GetString(script)).Groups[2].Value,out n) && n>=1 && n<=999) return n;
        }
        return 6;
    }
}
}
