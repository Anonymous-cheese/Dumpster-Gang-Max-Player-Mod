using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using System.Collections.Generic;

[assembly: AssemblyTitle("Dumpster Gang Max Player Mod")]
[assembly: AssemblyProduct("Dumpster Gang Max Player Mod")]
[assembly: AssemblyDescription("Local Steam mod installer and restore utility")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace SixPlayers {
internal sealed class Installer {
    public const string Title="Dumpster Gang Max Player Mod";
    public readonly Border Panel;
    readonly Window win;
    readonly TextBlock found,who,hint,state,info;
    readonly Button browse,undo,install;
    readonly TextBox folder;
    readonly UniformGrid choices;
    readonly Brush green,soft,amber=new SolidColorBrush(Color.FromRgb(255,203,128));
    string root;
    Package package;
    Setup setup;
    int slots;
    T Part<T>(string name) where T:class { return (T)Panel.FindName(name); }
    public Installer(Window window) {
        win=window;
        using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("Panel.xaml")) Panel=(Border)XamlReader.Load(input);
        found=Part<TextBlock>("Found"); who=Part<TextBlock>("Who"); hint=Part<TextBlock>("Hint");
        state=Part<TextBlock>("State"); info=Part<TextBlock>("Info"); choices=Part<UniformGrid>("Choices");
        folder=Part<TextBox>("Folder"); browse=Part<Button>("Browse"); undo=Part<Button>("Undo"); install=Part<Button>("Install");
        green=(Brush)Panel.FindResource("Accent"); soft=(Brush)Panel.FindResource("Soft");
        browse.Click+=(s,e)=>PickGame();
        install.Click+=(s,e)=>Run(false);
        undo.Click+=(s,e)=>Run(true);
    }
    void Status(string label,string text,bool caution=false) {
        state.Text=label; state.Foreground=caution?amber:green; info.Text=text;
    }
    void PickGame() {
        var dialog=new OpenFileDialog{Title="Select RaccoonGame.exe in the Dumpster Gang folder",
           Filter="Dumpster Gang (RaccoonGame.exe)|RaccoonGame.exe;RaccoonGame-Win64-Shipping.exe",CheckFileExists=true};
        if(Directory.Exists(root)) dialog.InitialDirectory=root;
        if(dialog.ShowDialog(win)==true) {
            try {
                string candidate=Game.FromExe(dialog.FileName);
                Game.Validate(candidate);
                LoadGame(candidate);
            } catch(Exception ex) {Error(ex);}
        }
    }
    public void LoadGame(string path) {
        root=path; setup=null;
        folder.Text=root??"Select RaccoonGame.exe"; folder.ToolTip=folder.Text;
        folder.CaretIndex=folder.Text.Length; folder.ScrollToEnd();
        install.IsEnabled=false; undo.Visibility=Visibility.Collapsed;
        Exception issue=null;
        if(!String.IsNullOrEmpty(root)) try { setup=new Setup(root); } catch(Exception ex) { issue=ex; }
        int existing=setup==null?6:setup.Slots;
        choices.Children.Clear();
        var counts=Enumerable.Range(5,6).ToList();
        if(!counts.Contains(existing)) { counts.Add(existing); counts.Sort(); }
        foreach(int n in counts) {
            var choice=new RadioButton{Content=n.ToString(), Margin=new Thickness(4,0,4,0), IsChecked=n==existing};
            choice.Checked+=(s,e)=>Choose(n);
            choices.Children.Add(choice);
        }
        Choose(existing);
        if(setup==null) {
            found.Text=issue==null?"In Steam, choose Manage → Browse local files to find the game.":"Check the selected installation.";
            found.Foreground=amber;
            if(issue==null) Status("Choose the game first","Click Browse and select RaccoonGame.exe inside your Dumpster Gang folder. Setup will check the files before installing.");
            else Status("Setup paused",issue.Message,true);
            return;
        }
        undo.Visibility=setup.CanUndo?Visibility.Visible:Visibility.Collapsed;
        install.IsEnabled=true;
        found.Text=setup.Build==Game.Target?"Steam build "+Game.Target+" matches the mod's target.":
          (setup.Build==""?"Unknown Steam build":"Steam build "+setup.Build)+"  •  This mod targets build "+Game.Target+".";
        found.Foreground=setup.Build==Game.Target?green:amber;
        Describe();
    }
    void Choose(int n) {
        slots=n;
        who.Text="1 host + "+(n-1)+(n==2?" friend":" friends");
        hint.Text=n==6?"Six is the default. Other lobby sizes are experimental.":"Experimental size. The game may still limit joins or spawn points.";
        hint.Foreground=n==6?soft:amber;
        if(setup!=null) Describe();
    }
    void Describe() {
        bool same=setup.Existing && setup.Active && setup.Slots==slots && setup.HasLoader;
        install.Content=setup.Existing?
                        (same?"_Check or update":"_Apply changes"):"_Install mod";
        string heading=setup.Existing?(setup.Active?"Six Players found  •  "+setup.Slots+" slots":"Six Players is currently disabled"):
            (setup.HasLoader?"Existing UE4SS loader found":"Ready to install");
        string plan=setup.HasLoader?"Setup keeps your loader and other mods.":"Setup adds UE4SS 4.0.0 and Six Players.";
        Status(heading,plan+" Close the game and disable any other lobby size mods first.");
    }
    bool Ask(string text) { return MessageBox.Show(win,text,Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes; }
    void Error(Exception ex) { MessageBox.Show(win,ex.Message,Title,MessageBoxButton.OK,MessageBoxImage.Warning); }
    void Run(bool restore) {
        try {
            Game.Closed();
            if(!restore && package==null) package=Package.Load();
            var now=new Setup(root);
            var tx=restore?now.Undo():now.Install(package,slots);
            if(tx.Steps.Count==0) {
                LoadGame(root);
                Status("Already configured  •  "+slots+" slots","Start Dumpster Gang through Steam. Go to Play With Friends → Host and create a new lobby. Press F8 to write diagnostics to UE4SS.log.");
                if(tx.Warnings.Count>0) MessageBox.Show(win,String.Join("\n\n",tx.Warnings),Title,MessageBoxButton.OK,MessageBoxImage.Warning);
                return;
            }
            if(restore || tx.Warnings.Count>0 || now.Existing && !now.CanUndo) {
                var lines=new List<string>(tx.Warnings);
                lines.Add(String.Join("\n",tx.Notes.Select(x=>"•  "+x)));
                lines.Add(restore?"Undo all changes made by this installer in this folder?":"Continue with setup?");
                if(!Ask(String.Join("\n\n",lines))) return;
            }
            if(restore) now.CommitUndo(); else tx.Commit();
            int selected=slots;
            LoadGame(root);
            if(setup==null) return;
            if(restore) Status("Previous configuration restored",setup.HasLoader?
                "Setup kept your UE4SS loader and other mods. Launch the game through Steam to use the restored settings.":
                "Setup removed the mod and its loader. You can start the game through Steam.");
            else {
                Game.Require(setup.Active && setup.Slots==selected && setup.HasLoader,"The saved settings could not be confirmed. Check the selected folder.");
                Status("Files verified  •  "+selected+" slots configured","Launch through Steam. Choose Play With Friends → Host and create a new lobby. Press F8 to write diagnostics to UE4SS.log.");
                install.Content="_Verify files";
            }
        } catch(Exception ex) { Error(ex); }
    }
    [STAThread]
    public static void Main() {
        try {
            bool first;
            using(var guard=new Mutex(true,@"Local\DumpsterGangSixPlayersSetup_021",out first)) {
                if(!first) {MessageBox.Show("Dumpster Gang Max Player Mod is already open.",Title);return;}
                var app=new Application();
                var win=new Window{Title=Title,SizeToContent=SizeToContent.WidthAndHeight,ResizeMode=ResizeMode.CanMinimize,
                    WindowStartupLocation=WindowStartupLocation.CenterScreen,MaxHeight=SystemParameters.WorkArea.Height,Background=new SolidColorBrush(Color.FromRgb(18,25,29))};
                var view=new Installer(win);
                var locations=Game.Find();
                view.LoadGame(locations.FirstOrDefault());
                win.Content=new ScrollViewer{Content=view.Panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
                app.Run(win);
            }
        } catch(Exception ex) { MessageBox.Show(ex.Message,Title,MessageBoxButton.OK,MessageBoxImage.Error); }
    }
}
}
