using System;
using System.Text;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace SixPlayers {
internal class Tests {
    static string basis;
    static int passed;
    static string Make(string name) {
        string root=Path.Combine(basis,name,@"steamapps\common\Dumpster Gang");
        Directory.CreateDirectory(Game.Bin(root));
        File.WriteAllText(Path.Combine(root,Game.RootExe),"MZstub");
        File.WriteAllText(Path.Combine(Game.Bin(root),Game.Ship),"MZstub");
        File.WriteAllText(Path.Combine(basis,name,"steamapps",Game.Manifest),"\"appid\" \"2870790\"\n\"installdir\" \"Dumpster Gang\"\n\"buildid\" \"27465015\"");
        return root;
    }
    static string P(string root,string key) {return Path.Combine(Game.Bin(root),key);}
    static void Put(string root,string key,string text) {
        string file=P(root,key);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file,text,new UTF8Encoding(false));
    }
    static void Check(bool test,string name) {
        if(!test) throw new Exception(name);
        Console.WriteLine("PASS "+name);
        ++passed;
    }
    static void Block(Action action,string name) {
        try {action();} catch(Exception e) {Console.WriteLine("BLOCKED "+e.Message.Split('\n')[0]); Check(true,name); return;}
        Check(false,name);
    }
    static void Undo(string root) {var obj=new Setup(root); obj.Undo(); obj.CommitUndo();}
    [STAThread]
    public static int Main() {
        try {
            basis=Path.GetFullPath(@"bin\test-"+Guid.NewGuid().ToString("N").Substring(0,8));
            string fake=Make("Juegos & amis é");
            string steam=Path.Combine(basis,"Steam");
            Directory.CreateDirectory(Path.Combine(steam,"steamapps"));
            string folder=Path.Combine(basis,"Juegos & amis é");
            File.WriteAllText(Path.Combine(steam,@"steamapps\libraryfolders.vdf"),"\"libraryfolders\"\n{\n\"1\" {\n\"path\" \""+folder.Replace(@"\",@"\\")+"\"\n}\n}");
            Check(Game.Discover(new[]{steam}).Single()==fake && Game.Build(fake)==Game.Target,"Steam custom library, spaces, ampersand and Unicode");
            Check(Game.FromExe(P(fake,Game.Ship))==fake && Game.FromExe(Path.Combine(fake,Game.RootExe))==fake,"manual selection of either executable");
            Block(()=>Game.Validate(steam),"wrong folder rejected");
            var mod=Package.Load();
            Check(mod.Files.Count==7,"loaded and verified all seven files directly from the executable");
            Check(Game.Hash(mod.WithLimit(6))==Game.Hash(mod.Files[Game.Script]),"default script is byte-identical");
            Block(()=>new Package(new byte[]{1,2,3}),"reject modified ZIP");
            Block(()=>mod.WithLimit(0),"invalid limit blocked");
            var plan=new Setup(fake).Install(mod,6);
            Check(plan.Steps.Count==8 && plan.Warnings.Count==0 && plan.Steps[0].Key==Snapshot.Name && plan.Steps.Last().Key==Game.Proxy,"first-install order, backup before all writes");
            plan.Commit();
            Check(Game.Payload.All(k=>Game.Hash(File.ReadAllBytes(P(fake,k)))==Game.Hash(mod.Files[k])),"clean install identical to supplied game files");
            Check(new Setup(fake).CanUndo && new Setup(fake).Active && new Setup(fake).Slots==6,"six-player configuration active with backup");
            Check(new Setup(fake).Install(mod,6).Steps.Count==0,"repeat install makes no changes");
            foreach(int n in new[]{5,7,8,9,10,6}) {
                var step=new Setup(fake).Install(mod,n);
                Check(step.Steps.Count==2 && step.Steps[1].Key==Game.Script,"only script and restore record change for "+n);
                step.Commit();
                Check(new Setup(fake).Slots==n,"saved slots "+n);
            }
            Undo(fake);
            Check(!Directory.EnumerateDirectories(Game.Bin(fake)).Any() && !File.Exists(Path.Combine(fake,Snapshot.Name)) &&
                !File.Exists(P(fake,Game.Proxy)) && File.ReadAllText(P(fake,Game.Ship))=="MZstub","restore clean game after repeated configuration changes");
            string old=Make("old");
            Put(old,Game.Proxy,"existing proxy");
            Put(old,Game.Core,"existing loader");
            Put(old,Game.Config,"existing settings");
            Put(old,Game.Mods+"OtherMod\\enabled.txt","keep");
            string other="OtherMod : 1\r\n  DumpsterGangSixPlayers : 0  ; disabled\r\nKeybinds : 1\r\n";
            Put(old,Game.ListFile,other);
            string custom="-- old mod\r\nlocal MAX_PLAYERS = 8\r\n";
            Put(old,Game.Script,custom);
            var start=new Setup(old);
            Check(start.Existing && !start.Active && start.Slots==8 && start.HasLoader,"read disabled older mod and custom count");
            var update=start.Install(mod,8);
            Check(update.Warnings.Count>=2,"warn before updating custom script and using nonstandard loader");
            update.Commit();
            Check(File.ReadAllText(P(old,Game.ListFile))==other.Replace(": 0",": 1") && new Setup(old).Active,"enable only our entry and keep comments");
            Check(File.ReadAllText(P(old,Game.Proxy))=="existing proxy" && File.ReadAllText(P(old,Game.Core))=="existing loader" &&
                File.ReadAllText(P(old,Game.Config))=="existing settings" && File.ReadAllText(P(old,Game.Mods+"OtherMod\\enabled.txt"))=="keep","preserve other mods, loader and settings");
            Undo(old);
            Check(File.ReadAllText(P(old,Game.Script))==custom && File.ReadAllText(P(old,Game.ListFile))==other && !File.Exists(P(old,Game.Marker)),"restore exact original disabled script and list");
            string otherMods=Make("Shared");
            new Setup(otherMods).Install(mod,7).Commit();
            File.AppendAllText(P(otherMods,Game.ListFile),"AnotherMod : 1\r\n");
            Put(otherMods,Game.Mods+"AnotherMod\\main.lua","still present");
            Undo(otherMods);
            Check(File.Exists(P(otherMods,Game.Core)) && File.Exists(P(otherMods,Game.Proxy)) &&
               File.ReadAllText(P(otherMods,Game.ListFile))=="AnotherMod : 1\r\n" &&
               File.ReadAllText(P(otherMods,Game.Mods+"AnotherMod\\main.lua"))=="still present" && !File.Exists(P(otherMods,Game.Script)),"undo after adding another mod leaves its loader and activation intact");
            string editedList=Make("UpdatedModList");
            new Setup(editedList).Install(mod,6).Commit();
            Put(editedList,Game.ListFile,"NewMod : 1\r\nDumpsterGangSixPlayers : 0\r\n");
            new Setup(editedList).Install(mod,9).Commit();
            Undo(editedList);
            Check(File.ReadAllText(P(editedList,Game.ListFile))=="NewMod : 1\r\n" && File.Exists(P(editedList,Game.Proxy)),
                "preserve a newly added mod entry even after re-enabling Six Players");
            string conflict=Make("Conflict");
            Put(conflict,Game.Proxy,"conflict");
            Block(()=>new Setup(conflict).Install(mod,6),"refuse to replace unrelated DLL");
            Check(File.ReadAllText(P(conflict,Game.Proxy))=="conflict" && !File.Exists(P(conflict,Game.Script)),"conflicting installation unchanged");
            string change=Make("Rollback");
            var tx=new Setup(change).Install(mod,6);
            Put(change,Game.Proxy,"created while pending");
            Block(()=>tx.Commit(),"detect concurrent file change at last step");
            Check(!Directory.Exists(P(change,Game.Ue)) && !File.Exists(Path.Combine(change,Snapshot.Name)) &&
                File.ReadAllText(P(change,Game.Proxy))=="created while pending","rollback all writes after late failure and preserve external file");
            string edits=Make("Edited");
            new Setup(edits).Install(mod,6).Commit();
            Put(edits,Game.Script,"-- hand edited");
            Block(()=>Undo(edits),"protect later edits from undo");
            Block(()=>new Setup(edits).Install(mod,8),"protect later edits from reconfiguration");
            File.AppendAllText(Path.Combine(edits,Snapshot.Name),"corrupt");
            Block(()=>new Setup(edits),"corrupted backup blocked");
            Block(()=>new ModList(Encoding.UTF8.GetBytes("DumpsterGangSixPlayers : 1\nDumpsterGangSixPlayers : 0\n")),"duplicate activation blocked");
            foreach(Encoding enc in new Encoding[]{Encoding.UTF8,Encoding.Unicode,Encoding.BigEndianUnicode,Game.Utf8}) {
                string text="Amis : 1\n; Built-in keybinds\nKeybinds : 1\n";
                var original=enc.GetPreamble().Concat(enc.GetBytes(text)).ToArray();
                var merged=new ModList(original).Enable();
                Check(enc.GetString(merged).Contains("Amis : 1\nDumpsterGangSixPlayers : 1\n; Built-in") &&
                    new ModList(merged).Restore(original).SequenceEqual(original),"mod list roundtrip "+enc.WebName+" BOM="+enc.GetPreamble().Length);
            }
            string wrong=Make("Future");
            File.WriteAllText(Path.Combine(basis,"Future","steamapps",Game.Manifest),"\"appid\" \"2870790\"\n\"installdir\" \"Dumpster Gang\"\n\"buildid\" \"28000000\"");
            Check(new Setup(wrong).Install(mod,6).Warnings.Count>0,"warn for newer game builds");
            Console.WriteLine("PASS TOTAL "+passed);
            return 0;
        } catch(Exception ex) {Console.WriteLine(ex);return 1;}
    }
}
}
