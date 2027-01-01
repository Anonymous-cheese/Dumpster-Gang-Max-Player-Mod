using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.Collections.Generic;

namespace SixPlayers {
internal sealed class ModList {
    readonly Encoding encoding;
    readonly byte[] bom;
    readonly string text, newline;
    readonly Match row;
    public string Original { get { return row==null ? null : row.Value; } }
    public bool Enabled { get { return row!=null && row.Groups["flag"].Value=="1"; } }
    static readonly Regex Entry = new Regex(@"(?im)^[ \t]*"+Game.Mod+@"[ \t]*:[ \t]*(?<flag>[01])[ \t]*(?:(?:;|#|//)[^\r\n]*)?(?=\r?$)");
    public ModList(byte[] bytes) {
        bytes = bytes ?? Game.Empty;
        encoding = Game.Utf8;
        bom = Game.Empty;
        foreach (var enc in new Encoding[]{Encoding.UTF8, Encoding.Unicode, Encoding.BigEndianUnicode}) {
            var prefix=enc.GetPreamble();
            if (bytes.Take(prefix.Length).SequenceEqual(prefix)) {
                bom=prefix;
                if(enc!=Encoding.UTF8) encoding=enc;
                break;
            }
        }
        try { text=encoding.GetString(bytes,bom.Length,bytes.Length-bom.Length); }
        catch(DecoderFallbackException) {
            Game.Require(bom.Length==0,"The text encoding of mods.txt is invalid. The file was left alone.");
            encoding=Encoding.GetEncoding(28591);
            text=encoding.GetString(bytes);
        }
        Game.Require(!text.Contains("\0") && !Regex.IsMatch(text,@"\r(?!\n)") && bytes.SequenceEqual(Encode(text)),
            "Unsupported mods.txt encoding. Save the file as UTF-8 before trying again.");
        newline=text.Contains("\r\n") || !text.Contains("\n") ? "\r\n" : "\n";
        var matches=Entry.Matches(text);
        var names=Regex.Matches(text,@"(?im)^[ \t]*"+Game.Mod+@"\b");
        Game.Require(matches.Count<=1 && matches.Count==names.Count,
            "Check mods.txt for duplicate or malformed DumpsterGangSixPlayers entries before continuing.");
        row = matches.Count==1 ? matches[0] : null;
    }
    byte[] Encode(string s) { return bom.Concat(encoding.GetBytes(s)).ToArray(); }
    public byte[] Enable() {
        if(row!=null) {
            int index=row.Groups["flag"].Index;
            return Encode(text.Remove(index,1).Insert(index,"1"));
        }
        string entry=Game.Mod+" : 1"+newline;
        var keys=Regex.Match(text,@"(?im)^[ \t]*(?:;[ \t]*Built-in keybinds|Keybinds[ \t]*:)");
        if(keys.Success) return Encode(text.Insert(keys.Index,entry));
        return Encode(text+((text.Length>0 && !text.EndsWith("\n"))?newline:"")+entry);
    }
    public byte[] Restore(byte[] original) {
        var old=new ModList(original);
        if(row==null && old.Original==null) return Encode(text);
        if(row==null) return Encode(old.Original+newline+text);
        int count=row.Length;
        if(old.Original==null) {
            int end=row.Index+count;
            if(end<text.Length) count+=text[end]=='\r'?2:1;
        }
        return Encode(text.Remove(row.Index,count).Insert(row.Index,old.Original??""));
    }
}

internal sealed class Saved {
    public byte[] Original;
    public string Last;
}

internal sealed class Snapshot : Dictionary<string,Saved> {
    const string Header = "Dumpster Gang Six Players / Restore 1\n";
    public const string Name="SixPlayers.restore";
    public byte[] Bytes() {
        var sb=new StringBuilder(Header);
        foreach (string key in Game.Payload) if(ContainsKey(key)) {
            var rec=this[key];
            sb.Append(key).Append('|').Append(rec.Last).Append('|')
                .Append(rec.Original==null ? "-" : Convert.ToBase64String(rec.Original)).Append('\n');
        }
        return Game.Utf8.GetBytes(sb.ToString()+Game.Hash(Game.Utf8.GetBytes(sb.ToString())));
    }
    public static Snapshot Read(byte[] data) {
        var snap=new Snapshot();
        if(data==null) return snap;
        const string error="The existing SixPlayers.restore backup is invalid. Keep it for manual recovery. Nothing was changed.";
        string text=Game.Utf8.GetString(data);
        Game.Require(text.StartsWith(Header) && text.Length>Header.Length+64,error);
        string body=text.Substring(0,text.Length-64);
        Game.Require(Game.Hash(Game.Utf8.GetBytes(body))==text.Substring(text.Length-64),error);
        foreach(string line in body.Substring(Header.Length).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)) {
            string[] p=line.Split('|');
            Game.Require(p.Length==3 && Game.Payload.Contains(p[0]) && !snap.ContainsKey(p[0]) && Regex.IsMatch(p[1],@"^[a-f0-9]{64}$"),error);
            Game.Require(p[2]=="-" || p[0]==Game.ListFile || p[0]==Game.Script,error);
            snap.Add(p[0],new Saved{Last=p[1],Original=p[2]=="-"?null:Convert.FromBase64String(p[2])});
        }
        Game.Require(snap.Count>0 && (Game.Loader.All(k=>snap.ContainsKey(k)) || Game.Loader.All(k=>!snap.ContainsKey(k))),error);
        return snap;
    }
}

internal sealed class Change {
    public string FileName, Key;
    public byte[] Before, After;
}

internal sealed class Transaction {
    public readonly string Root;
    public readonly List<Change> Steps = new List<Change>();
    public readonly List<string> Warnings = new List<string>();
    public readonly List<string> Notes = new List<string>();
    readonly List<string> created = new List<string>();
    public Transaction(string root) {
        Root=Path.GetFullPath(root);
        Game.Validate(Root);
        foreach(var k in Game.Payload) PathFor(k);
        PathFor(Snapshot.Name);
    }
    static FileAttributes? Attributes(string path) {
        try {return File.GetAttributes(path);}
        catch(FileNotFoundException){return null;}
        catch(DirectoryNotFoundException){return null;}
    }
    public string PathFor(string key) {
        Game.Require(key==Snapshot.Name || Game.Payload.Contains(key),"Unexpected install destination.");
        string relative=key==Snapshot.Name?key:Game.Win+key;
        string p=Root;
        foreach(string part in relative.Split('\\')) {
            p=Path.Combine(p,part);
            var a=Attributes(p);
            if(a.HasValue) Game.Require((a.Value & FileAttributes.ReparsePoint)==0,"A linked mod path was found. Setup will not write through it.\n"+p);
        }
        Game.Require(!Directory.Exists(p),"A folder is blocking "+p+".");
        return p;
    }
    public byte[] Read(string key) {
        string path=PathFor(key);
        if(Attributes(path)==null) return null;
        long max=key==Game.Core ? 100000000 : key==Snapshot.Name ? 24000000 : 8000000;
        Game.Require(new FileInfo(path).Length<=max,"The file is unexpectedly large. Check "+path+".");
        return File.ReadAllBytes(path);
    }
    public void Set(string key,byte[] before,byte[] after) {
        if(Game.Hash(before)==Game.Hash(after)) return;
        string path=PathFor(key);
        Game.Require(before==null || (File.GetAttributes(path)&FileAttributes.ReadOnly)==0,"This file is read-only. No changes were made.\n"+path);
        Steps.Add(new Change{Key=key,FileName=path,Before=before,After=after});
    }
    void CreateParents(string dir) {
        if(Directory.Exists(dir)) return;
        CreateParents(Path.GetDirectoryName(dir));
        Directory.CreateDirectory(dir); created.Add(dir);
    }
    void Write(Change step,byte[] old,byte[] data) {
        string p=PathFor(step.Key);
        Game.Require(Game.Hash(Read(step.Key))==Game.Hash(old),"A file changed during setup. Check "+p+" and try again.");
        if(data==null) {File.Delete(p); return;}
        CreateParents(Path.GetDirectoryName(p));
        string tmp=Path.Combine(Path.GetDirectoryName(p),".six-"+Guid.NewGuid().ToString("N").Substring(0,12)+".tmp");
        bool staged=false;
        try {
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                staged=true; f.Write(data,0,data.Length); f.Flush(true);
            }
            if(old==null) File.Move(tmp,p); else File.Replace(tmp,p,null);
            staged=false;
        } finally { if(staged) File.Delete(tmp); }
    }
    public void Commit() {
        Game.Closed(); Game.Validate(Root);
        var done=new List<Change>();
        try {
            foreach(var step in Steps) {
                Write(step,step.Before,step.After);
                done.Add(step);
                Game.Require(Game.Hash(Read(step.Key))==Game.Hash(step.After),"Could not verify "+step.FileName+".");
            }
        } catch(Exception ex) {
            var failed=new List<string>();
            done.Reverse();
            foreach(var step in done) {
                if(step.Key==Snapshot.Name && step.Before==null && failed.Count>0) continue;
                try {Write(step,step.After,step.Before);}
                catch(Exception) {failed.Add(step.FileName);}
            }
            created.Reverse();
            foreach(var d in created) RemoveEmpty(d);
            if(failed.Count>0) throw new IOException("Setup stopped. These files could not be rolled back. Keep the backup and check them before starting the game.\n"+String.Join("\n",failed)+"\n"+ex.Message);
            string reason=ex is UnauthorizedAccessException ? "Windows denied write access. Use a writable Steam library or check the folder permissions.\n" : "";
            throw new IOException(reason+ex.Message+"\n"+(done.Count==0?"No files were changed.":"The changes were rolled back."),ex);
        }
    }
    public static void RemoveEmpty(string path) {
        try {
            if(Directory.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0 &&
                !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path,false);
        } catch (Exception) {}
    }
}
}
