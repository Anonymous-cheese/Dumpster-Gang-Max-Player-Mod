using System;
using System.Collections.Generic;
using System.Text;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SixPlayers {
internal sealed class Setup {
    public readonly Transaction Tx;
    public readonly string Build;
    public readonly bool Existing, Active, HasLoader, CanUndo;
    public readonly int Slots;
    readonly byte[] backup;
    readonly Snapshot saved;
    readonly string bin;
    readonly Dictionary<string,byte[]> current = new Dictionary<string,byte[]>();
    readonly ModList entries;
    static readonly string[] Alternate = {"xinput1_3.dll","xinput1_4.dll","version.dll","winmm.dll","dinput8.dll","dsound.dll","dxgi.dll","winhttp.dll"};
    public Setup(string root) {
        Tx=new Transaction(root);
        bin=Game.Bin(root);
        Build=Game.Build(root);
        backup=Tx.Read(Snapshot.Name);
        saved=Snapshot.Read(backup);
        CanUndo=saved.Count>0;
        foreach(var key in Game.Payload) current[key]=Tx.Read(key);
        entries=new ModList(current[Game.ListFile]);
        HasLoader=current[Game.Core]!=null;
        Existing=current[Game.Script]!=null;
        Slots=Package.GetLimit(current[Game.Script]);
        Active=Existing && (current[Game.Marker]!=null || entries.Enabled);
    }
    bool Unchanged(string key) {return saved.ContainsKey(key) && Game.Hash(current[key])==saved[key].Last;}
    void Stage(string key,byte[] after) {
        byte[] before=current[key];
        if(Game.Hash(before)==Game.Hash(after)) return;
        if(!saved.ContainsKey(key)) saved[key]=new Saved{Original=before};
        else if(key==Game.ListFile && before!=null && !Unchanged(key))
            saved[key].Original=entries.Restore(saved[key].Original);
        else if(before!=null && !Unchanged(key) && key!=Game.ListFile)
            throw new InvalidDataException("This file was changed outside setup. Back up your edits and restore the installed version before replacing it.\n"+key);
        saved[key].Last=Game.Hash(after);
        Tx.Set(key,before,after);
    }
    public Transaction Install(Package pkg,int count) {
        if(Build!=Game.Target) Tx.Warnings.Add((Build==""?"Steam build could not be verified.":"Steam reports build "+Build+".")+" This mod targets build "+Game.Target+".");
        bool alternate=Alternate.Any(x=>File.Exists(Path.Combine(bin,x)));
        bool proxy=current[Game.Proxy]!=null;
        bool loose=File.Exists(Path.Combine(bin,"UE4SS.dll"));
        if(!HasLoader) {
            Game.Require(!alternate && !proxy && !loose && current[Game.Config]==null && current[Game.License]==null,
                "An incomplete loader or another DLL loader is present. Setup won't replace it. Check the existing UE4SS installation first.");
            Game.Require(!saved.ContainsKey(Game.Core),"The loader was removed outside setup. Undo setup before reinstalling.");
            foreach(var k in Game.Loader) Stage(k,pkg.Files[k]);
            Tx.Notes.Add("Install UE4SS 4.0.0");
        } else {
            Game.Require(proxy || alternate,"UE4SS.dll is present but its loader is missing. Repair your existing UE4SS installation first.");
            Game.Require(current[Game.Core].Length>0 && (!proxy || current[Game.Proxy].Length>0),"An existing loader file is empty. Repair UE4SS first.");
            if(!proxy || Game.Hash(current[Game.Core])!=Game.Hash(pkg.Files[Game.Core]) ||
               Game.Hash(current[Game.Proxy])!=Game.Hash(pkg.Files[Game.Proxy]))
                Tx.Warnings.Add("Your existing UE4SS loader differs from the bundled version. Setup will keep it. Compatibility is unverified.");
            Tx.Notes.Add("Keep the existing UE4SS loader and settings");
        }
        if(Existing && Game.Hash(current[Game.Script])!=Game.Hash(pkg.WithLimit(Slots)) && !Unchanged(Game.Script))
            Tx.Warnings.Add("An older or customized Six Players script is present. Setup will back it up and replace it. Custom edits will not be merged.");
        string mods=Path.Combine(bin,Game.Mods);
        if(Directory.Exists(mods)) {
            var others=Directory.GetDirectories(mods).Select(x=>Path.GetFileName(x)).Where(x=>!Game.Equal(x,Game.Mod) &&
                Regex.IsMatch(x,@"(?i)(more.?players|player.?limit|bigger.?lobb|multiplayer|lobby.?size|player.?cap)")).ToArray();
            if(others.Length>0) Tx.Warnings.Add("Another lobby mod may conflict. Disable it first if active. Setup will leave it alone.\n"+String.Join(", ",others));
        }
        Stage(Game.Script,pkg.WithLimit(count));
        if(current[Game.Marker]==null) Stage(Game.Marker,Game.Empty);
        Stage(Game.ListFile,entries.Enable());
        if(Tx.Steps.Count>0) {
            Tx.Notes.Add("Enable Six Players 0.2.1 for "+count+" total players");
            Tx.Set(Snapshot.Name,backup,saved.Bytes());
            Tx.Steps.Sort((a,b)=>Order(a.Key).CompareTo(Order(b.Key)));
        }
        return Tx;
    }
    static int Order(string key) {
        if(key==Snapshot.Name) return -1;
        return Array.IndexOf(Game.Payload,key);
    }
    bool CanRemoveLoader() {
        if(!Game.Loader.All(k=>Unchanged(k))) return false;
        if(current[Game.ListFile]!=null && !Unchanged(Game.ListFile)) return false;
        foreach(string k in new[]{Game.Script,Game.Marker,Game.ListFile})
            if(current[k]!=null && (!saved.ContainsKey(k) || saved[k].Original!=null)) return false;
        string folder=Path.Combine(bin,Game.Ue);
        var allowed=new HashSet<string>(Game.Payload.Select(x=>Path.Combine(bin,x)),StringComparer.OrdinalIgnoreCase);
        allowed.Add(Path.Combine(folder,"UE4SS.log"));
        string[] subdirs={Game.Mods,Game.Folder,Game.Folder+"Scripts"};
        foreach(string sub in subdirs) allowed.Add(Path.Combine(bin,sub.TrimEnd('\\')));
        foreach(string sub in new[]{Game.Ue}.Concat(subdirs)) {
            string dir=Path.Combine(bin,sub);
            if(Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any(x=>!allowed.Contains(x))) return false;
        }
        return true;
    }
    public Transaction Undo() {
        Game.Require(CanUndo,"No installation backup was found in this game folder.");
        bool remove=CanRemoveLoader();
        if(remove) Tx.Set(Game.Proxy,current[Game.Proxy],null);
        foreach(string k in new[]{Game.Script,Game.Marker,Game.ListFile}) if(saved.ContainsKey(k)) {
            byte[] previous=saved[k].Original;
            if(!Unchanged(k) && current[k]!=null) {
                if(k==Game.ListFile) previous=entries.Restore(previous);
                else throw new InvalidDataException("A file changed since setup. Undo stopped to protect your edits.\n"+k);
            }
            Tx.Set(k,current[k],previous);
        }
        if(remove) foreach(string k in new[]{Game.Core,Game.Config,Game.License}) Tx.Set(k,current[k],null);
        Tx.Notes.Add(saved.ContainsKey(Game.Script) && saved[Game.Script].Original==null ? "Six Players will be removed" : "Your previous Six Players configuration will be restored");
        if(remove) Tx.Notes.Add("The unchanged UE4SS loader added by setup will be removed");
        else if(HasLoader) Tx.Notes.Add("Your UE4SS loader and other mods will stay in place");
        Tx.Set(Snapshot.Name,backup,null);
        return Tx;
    }
    public void CommitUndo() {
        Tx.Commit();
        if(saved.ContainsKey(Game.Script) && saved[Game.Script].Original==null) {
            Transaction.RemoveEmpty(Path.Combine(bin,Game.Folder+"Scripts"));
            Transaction.RemoveEmpty(Path.Combine(bin,Game.Folder));
        }
        if(Tx.Steps.Any(x=>x.Key==Game.Core)) {
            Transaction.RemoveEmpty(Path.Combine(bin,Game.Mods));
            Transaction.RemoveEmpty(Path.Combine(bin,Game.Ue));
        }
    }
}
}
