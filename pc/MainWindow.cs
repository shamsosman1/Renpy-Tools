using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace RenpyTools
{
    /// <summary>The games on this computer, a page for each, and the settings. A line at the bottom says what is going on.</summary>
    sealed class MainWindow : Window
    {
        /// <summary>For messages that come from elsewhere.</summary>
        public static MainWindow Shown;

        readonly StackPanel list = new StackPanel { Margin = new Thickness(18), MaxWidth = 640 };
        readonly ScrollViewer scroll;
        readonly Border line = Ui.Box(null, Ui.Card, 0, new Thickness(18, 10, 18, 10));
        readonly object jobs = new object();
        StackPanel card;
        Action page;
        string said = "";
        bool working, failed;
        DateTime looked;
        /// <summary>Kept when sending fails, so that it does not have to be typed again.</summary>
        readonly Dictionary<string, string> notes = new Dictionary<string, string>();
        /// <summary>It stays the same one when the page is drawn again, or what the user types would be lost.</summary>
        readonly TextBox find = Ui.Field("", 60);
        readonly TextBlock findHint = Ui.Words("", 14, Ui.Dim), noneFound = Ui.Words("", 14, Ui.Dim);
        /// <summary>The games on the first page, each with its name as the tag.</summary>
        Panel shownGames;

        /// <summary>For a dark title bar. Older versions of Windows 10 just say no.</summary>
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);

        public MainWindow()
        {
            Shown = this;
            Title = "Renpy Tools";
            Width = 560;
            Height = Math.Min(820, SystemParameters.WorkArea.Height - 40);
            MinWidth = 420;
            MinHeight = 360;
            Background = Ui.Back;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var all = new DockPanel();
            DockPanel.SetDock(line, Dock.Bottom);
            all.Children.Add(line);
            scroll = Ui.Scroll(list);
            all.Children.Add(scroll);
            Content = all;
            AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Polite);
            find.TextChanged += (s, e) => Find();
            findHint.IsHitTestVisible = false;
            findHint.Margin = new Thickness(12, 0, 0, 0);
            Go(Games);
            SourceInitialized += (s, e) =>
            {
                int dark = 1;
                DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, 4);
            };
            // What a game says about itself, such as its name.
            Game.Changed = () => Later(() =>
            {
                if (said == Game.Starting) said = "";
                if (!working) Refresh();
            });
        }

        public void ToFront()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        // Pieces -------------------------------------------------------------------------

        void Go(Action to)
        {
            page = to;
            Refresh();
            scroll.ScrollToTop();
        }

        void Refresh()
        {
            FlowDirection = Lang.Direction;
            bool finding = find.IsKeyboardFocusWithin;
            list.Children.Clear();
            list.MaxWidth = 640;
            card = list;
            page();
            if (finding) find.Focus();
            ShowLine();
        }

        void ShowLine()
        {
            line.Child = Ui.Words(said, 14, working || failed ? Ui.Warn : Ui.LightGreen);
            line.Visibility = said == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        void Heading(string text, Button before, Button after)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            if (before != null)
            {
                before.Margin = new Thickness(0, 0, 12, 0);
                row.Children.Add(before);
            }
            if (after != null)
            {
                DockPanel.SetDock(after, Dock.Right);
                row.Children.Add(after);
            }
            row.Children.Add(Ui.Words(text, 24, Ui.Text, true));
            list.Children.Add(row);
        }

        /// <summary>What follows goes into a new card.</summary>
        void Card(string title)
        {
            card = new StackPanel();
            Border box = Ui.Box(card, Ui.Card, 12, new Thickness(16));
            box.Margin = new Thickness(0, 0, 0, 12);
            list.Children.Add(box);
            if (title != null) card.Children.Add(Ui.Words(title, 17, Ui.Text, true));
        }

        void Text(string text, Brush color = null)
        {
            TextBlock view = Ui.Words(text, 14, color ?? Ui.Dim);
            view.Margin = new Thickness(0, 5, 0, 3);
            card.Children.Add(view);
        }

        Button Button(string label, bool main, Action action)
        {
            Button view = Ui.Button(label, main ? Ui.Green : Ui.Key, action);
            view.Margin = new Thickness(0, 8, 0, 0);
            card.Children.Add(view);
            return view;
        }

        // Doing things ---------------------------------------------------------------------

        public void Say(string text, bool wrong = false)
        {
            if (text != "") App.Log(text);
            said = text;
            failed = wrong;
            ShowLine();
        }

        void Later(Action action)
        {
            Dispatcher.BeginInvoke(action);
        }

        /// <summary>Runs something that takes a while, one thing at a time. It returns what to tell the user.</summary>
        void Job(string doing, Func<string> job)
        {
            if (working)
            {
                Say("Wait until this is done: " + said);
                return;
            }
            working = true;
            Say(doing);
            new Thread(() =>
            {
                string result;
                bool wrong = false;
                try
                {
                    result = job();
                }
                catch (Exception e)
                {
                    App.Log(e.ToString());
                    wrong = true;
                    result = e.Message;
                }
                Later(() =>
                {
                    working = false;
                    Say(result, wrong);
                    Refresh();
                });
            }) { IsBackground = false, Name = "job" }.Start();
        }

        void Try(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                App.Log(e.ToString());
                Say(e.Message, true);
            }
        }

        static void Open(string link)
        {
            Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
        }

        string Pick(string title, string filter)
        {
            var pick = new OpenFileDialog { Title = Lang.T(title), Filter = filter };
            return pick.ShowDialog(this) == true ? pick.FileName : null;
        }

        // The first page ---------------------------------------------------------------------

        void Games()
        {
            Heading("Renpy Tools", null, Ui.Button("⚙  Settings", Ui.Key, () => Go(Options)));
            LookQuietly();
            if (Updates.Found != null)
            {
                Card("Version " + Updates.Found.Text("version") + " is available.");
                InstallButton();
                Button("What is new", false, () => Go(Options));
            }
            List<Game> games = Game.All(), old = games.Where(i => i.Added && !Editors.Own(i) && Editors.Outdated(i)).ToList();
            if (old.Count > 0)
            {
                Card(null);
                Text("Games that need an update: " + string.Join(", ", old.Select(i => i.Name)), Ui.Warn);
                Button("Update all", true, () => Job("Updating…", () => Editors.UpdateAll(old)));
            }
            bool grid = Settings.Get("grid") != null;
            if (games.Count > 0)
            {
                var ways = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (bool one in new[] { false, true })
                {
                    bool tiles = one;
                    Button way = Ui.Button(tiles ? "Grid" : "List", tiles == grid ? Ui.Green : Ui.Key, () =>
                    {
                        Settings.Set("grid", tiles ? (object)true : null);
                        Refresh();
                    });
                    way.Margin = new Thickness(6, 0, 0, 0);
                    ways.Children.Add(way);
                }
                var top = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                DockPanel.SetDock(ways, Dock.Right);
                top.Children.Add(ways);
                foreach (FrameworkElement one in new FrameworkElement[] { find, findHint }) if (one.Parent != null) ((Panel)one.Parent).Children.Remove(one);
                findHint.Text = Lang.T("Search by name");
                AutomationProperties.SetName(find, findHint.Text);
                var search = new Grid();
                search.Children.Add(find);
                search.Children.Add(findHint);
                top.Children.Add(search);
                list.Children.Add(top);
            }
            shownGames = new StackPanel();
            if (grid)
            {
                // As many next to each other as the window has room for.
                var tiles = new UniformGrid { Margin = new Thickness(0, 0, -10, 0) };
                tiles.SizeChanged += (s, e) => tiles.Columns = Math.Max(2, (int)(e.NewSize.Width / 165));
                list.MaxWidth = 1400;
                shownGames = tiles;
            }
            foreach (Game game in games) shownGames.Children.Add(Row(game, grid));
            list.Children.Add(shownGames);
            noneFound.Text = Lang.T("No game has this name.");
            noneFound.Margin = new Thickness(0, 0, 0, 12);
            list.Children.Add(noneFound);
            Find();
            Card("Add a game");
            Text("Choose the program (.exe) of a Ren'Py, Unity, Unreal or RPG Maker game. Other games in the same place then show up by themselves.");
            Button("Choose a game", games.Count == 0, () =>
            {
                string file = Pick("Choose the program of a game", "Ren'Py, Unity, Unreal, RPG Maker|*.exe");
                if (file == null) return;
                string folder = UnrealGames.Folder(file);
                string real = Game.Real(folder);
                if (real == null)
                {
                    Say((UnityGames.Is(file) ? UnityGames.Problem(file) : UnrealGames.Program(folder) != null ? UnrealGames.Problem(folder) : null) ?? "This is not a Ren'Py, Unity, Unreal or RPG Maker game: " + Path.GetFileName(file), true);
                    return;
                }
                Game game = Game.At(real);
                game.List();
                Say("");
                Go(() => One(game));
            });

            if (Voices.Any)
            {
                Card("Voices");
                Text("The voices take 600 MB of storage, so that they need less memory. You can delete them and download them again later.");
                Button("Delete the voices", false, () =>
                {
                    if (Ui.Sure(this, "Delete the voices?", "Games then play without voices.", "Delete")) Job("Deleting…", () =>
                    {
                        Voices.Delete();
                        return "Deleted.";
                    });
                });
            }

            Card("Request a tool");
            Text("Is there something you would like this app to do for all games? Describe it, and it is sent to the app's page on GitHub.");
            Ask("tool", null, "Request a tool", "What should the tool do?");
        }

        /// <summary>Shows only the games whose name has what the user typed. Spaces, signs and accents do not matter.</summary>
        void Find()
        {
            string text = find.Text.Trim();
            findHint.Visibility = find.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            int found = 0;
            foreach (FrameworkElement one in shownGames.Children)
            {
                bool fits = text == "" || CultureInfo.CurrentCulture.CompareInfo.IndexOf((string)one.Tag, text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreSymbols) >= 0;
                one.Visibility = fits ? Visibility.Visible : Visibility.Collapsed;
                if (fits) found++;
            }
            noneFound.Visibility = text != "" && found == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        Button Row(Game game, bool grid)
        {
            bool added = game.Added, newer = added && Editors.Newer(game), old = newer || added && Editors.Outdated(game);
            var row = new DockPanel();
            var icon = new Image { Width = 44, Height = 44, Margin = grid ? new Thickness(0, 4, 0, 8) : new Thickness(0, 0, 12, 0), Source = Picture(game) };
            if (grid) DockPanel.SetDock(icon, Dock.Top);
            row.Children.Add(icon);
            if (added)
            {
                Button play = Ui.Button("Play", Ui.Green, () => Play(game), game.Name + ": Play");
                DockPanel.SetDock(play, grid ? Dock.Bottom : Dock.Right);
                if (grid) play.Margin = new Thickness(0, 10, 0, 0);
                row.Children.Add(play);
            }
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Ui.Words(game.Name, 16, Ui.Text, true));
            words.Children.Add(Ui.Words(!added ? "Not added yet" : newer ? "New official editor available" : old ? "Needs an update: tap here" : Editors.Now(game).Count > 0 || !game.IsRenpy && Editors.Official(game) != null ? "Ready" : "Ready, with the basic editor", 13, !added ? Ui.Dim : old ? Ui.Warn : Ui.LightGreen));
            if (grid)
            {
                words.VerticalAlignment = VerticalAlignment.Top;
                foreach (TextBlock one in words.Children) one.TextAlignment = TextAlignment.Center;
            }
            row.Children.Add(words);
            Button all = Ui.Button("", Ui.Card, () => Go(() => One(game)), game.Name);
            all.Content = row;
            all.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            if (grid) all.VerticalContentAlignment = VerticalAlignment.Stretch;
            all.Padding = new Thickness(12);
            all.Margin = new Thickness(0, 0, grid ? 10 : 0, 10);
            all.Tag = game.Name;
            return all;
        }

        void Play(Game game, bool narrow = false)
        {
            Try(() => Say(game.Play(narrow)));
        }

        static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();

        static ImageSource Picture(Game game)
        {
            ImageSource found;
            if (icons.TryGetValue(game.Folder, out found)) return found;
            try
            {
                using (System.Drawing.Icon icon = System.Drawing.Icon.ExtractAssociatedIcon(game.Exe))
                    found = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            }
            catch (Exception e)
            {
                App.Log("icon: " + e.Message);
            }
            return icons[game.Folder] = found;
        }

        // Settings ------------------------------------------------------------------------------

        void Options()
        {
            Heading("Settings", Ui.Button("Back", Ui.Key, () => Go(Games)), null);
            Card("Language");
            Text("The app and the panel over the game use this language. Names that come from a game stay as they are, and the voices speak English.");
            Choice("", "Same as Windows");
            for (int i = 0; i < Lang.Codes.Length; i++) Choice(Lang.Codes[i], Lang.Names[i]);

            Card("Updates");
            Text("This is version " + App.Version + ". The app looks for updates by itself when you open it. That asks GitHub, and sends nothing about you or your games.");
            if (Updates.Found != null)
            {
                Text("Version " + Updates.Found.Text("version") + " is available.\n" + Updates.Found.Text("body"), Ui.Text);
                InstallButton();
            }
            Button("Look for updates", false, () => Job("Looking for updates…", () => News(Updates.Look())
                + (Updates.Found == null ? "The app is up to date." : "There is a new version of the app.")));

            Card("Make your own tool");
            Text("The code of this app is free for everyone. The guide shows how to make an editor for your game, or an app of your own.");
            Button("Open the guide", false, () => Open(Web.Guide));
        }

        static string News(string editors)
        {
            return editors == "" ? "" : "New editors for: " + editors + ". Open the game's page to use them. ";
        }

        /// <summary>When the app opens, and once an hour at most. Without internet it says nothing.</summary>
        void LookQuietly()
        {
            if (DateTime.UtcNow - looked < TimeSpan.FromHours(1)) return;
            looked = DateTime.UtcNow;
            ThreadPool.QueueUserWorkItem(s =>
            {
                try
                {
                    string editors = Updates.Look();
                    if (editors == "" && Updates.Found == null) return;
                    Later(() =>
                    {
                        if (working) return;
                        if (editors != "") Say(News(editors).Trim());
                        Refresh();
                    });
                }
                catch (Exception e)
                {
                    App.Log("updates: " + e.Message);
                }
            });
        }

        void InstallButton()
        {
            string version = Updates.Found.Text("version");
            Button("Install version " + version, true, () => Job("Downloading version " + version + "…", () =>
            {
                Updates.Install();
                Later(Application.Current.Shutdown);
                return "Installed. The app opens again…";
            }));
        }

        void Choice(string code, string name)
        {
            Button(name, Lang.Chosen == code, () =>
            {
                Lang.Choose(code);
                Refresh();
            });
        }

        // One game ------------------------------------------------------------------------------

        void One(Game game)
        {
            Heading(game.Name, Ui.Button("Back", Ui.Key, () => Go(Games)), null);
            if (game.Exe == null)
            {
                Card(null);
                Text("The folder of this game is gone: " + game.Folder, Ui.Warn);
                Forget(game);
                return;
            }
            if (!game.Added)
            {
                Card("Add Renpy Tools to this game");
                Text(!game.IsRenpy ? "This puts a few small files into the game's folder. No file of the game is replaced. Your saves are not changed, and you can take it out again."
                    : "This puts one small file into the game's folder. The game itself and your saves are not changed, and you can take it out again.");
                bool needs = UnrealGames.Needs(game);
                if (needs) Text("An Unreal game also needs UE4SS, a free tool by other people. The app downloads it once (" + UnrealGames.Mb + " MB) from its page on GitHub, and checks it.");
                Button(needs ? "Download and add" : "Add", true, () => Job("Adding…", () =>
                {
                    Editors.AddTo(game);
                    return "Added. Close the game fully if it is open, then tap Play.";
                }));
                Request(game);
                SavesOf(game);
                if (game.Listed)
                {
                    Card(null);
                    Forget(game);
                }
                return;
            }

            Card(null);
            Button("Play", true, () => Play(game));
            if (game.Exe32 != null) Button("Play the 32-bit version", false, () => Play(game, true));
            Text("Load a save, then tap the green EDIT button that floats over the game.");
            Text("The F8 key does the same, also when the game holds on to the mouse.");
            Text(game.IsUnity || game.IsUnreal ? "If you do not see the button, press Alt and Enter in the game to leave full screen." : game.IsMaker ? "If you do not see the button, press F4 in the game to leave full screen." : "If you do not see the button, press F in the game to leave full screen.");
            if (!game.IsRenpy)
            {
                Text("Save in the game before you change something. A wrong value can make a game close.");
            }
            if (Editors.Outdated(game))
            {
                Text("This app brings a newer version of what is in the game.", Ui.Warn);
                Button("Update the game's files", true, () => Job("Updating…", () =>
                {
                    Editors.AddTo(game);
                    return "Updated. Close the game fully if it is open, then tap Play.";
                }));
            }
            EditorsOf(game);
            Request(game);
            VoicesOf(game);
            SavesOf(game);
            if (game.IsRenpy) ModsOf(game);

            Card("Remove");
            Text("Takes our files out of the game. Backups of your saves stay in this app.");
            Button("Remove Renpy Tools from this game", false, () =>
            {
                if (Ui.Sure(this, "Remove it from " + game.Name + "?", "Your saved values and imported editors for this game are deleted from this app too.", "Remove")) Job("Removing…", () =>
                {
                    Editors.RemoveFrom(game);
                    game.List();
                    return "Removed. Close the game fully if it is open.";
                });
            });
        }

        void Forget(Game game)
        {
            Button("Take it off the list", false, () =>
            {
                game.Forget();
                Say("");
                Go(Games);
            });
        }

        void EditorsOf(Game game)
        {
            Card("Editors");
            Dictionary<string, object> now = Editors.Now(game), official = Editors.Official(game);
            if (now.Count > 0)
            {
                Text((now.Yes("official") ? "Official editor: " : "Editor with code: ") + now.Text("name"), Ui.Text);
                if (!now.Yes("official")) Text("\"Update all\" does not touch this game, so that your own editor stays.");
                if (Editors.Newer(game)) Text("New official editor available", Ui.Warn);
                Button("Turn off " + now.Text("name"), false, () => Job("Turning off…", () =>
                {
                    Editors.StopEditor(game);
                    return "Turned off. The game notices the next time it starts.";
                }));
            }
            if (official != null && game.IsRenpy && !now.Yes("official"))
            {
                Text("There is an official editor for this game, made for version " + official.Text("made_for") + ".");
                Button("Use the official editor", true, () => Job("Adding the editor…", () =>
                {
                    Editors.UseOfficial(game, official);
                    return "Added. It starts the next time you open the game.";
                }));
            }
            if (!game.IsRenpy && official != null) Text("This game has an official editor, made for version " + official.Text("made_for") + ". It has its own pages when you open the editor, and you can still search for any other value.", Ui.Text);
            else if (!game.IsRenpy) Text("This game uses the automatic basic editor. You can search for any value, change it, lock it and undo it. Values you save stay on the page \"My values\".", Ui.Text);
            else if (official == null && now.Count == 0) Text("This game uses the automatic basic editor. Nobody has made a special editor with buttons for it yet. You can still search for any value, change it, lock it and undo it, and use the tools.", Ui.Text);
            foreach (string name in game.KeptList("editors").Select(i => (i as Dictionary<string, object>).Text("name")))
            {
                string one = name;
                Button("Remove " + one, false, () =>
                {
                    if (Ui.Sure(this, "Remove " + one + "?", "The editor is deleted from this app.", "Remove")) Job("Removing…", () =>
                    {
                        Editors.DropImported(game, one);
                        return one + " is removed.";
                    });
                });
            }
            Button("Import an editor from a file", false, () => Import(game));
            Button("Share my values and presets", false, () => Try(() =>
            {
                byte[] data = Editors.Export(game);
                var place = new SaveFileDialog { FileName = game.Name + ".renpytools.json", Filter = "Renpy Tools|*.json" };
                if (place.ShowDialog(this) != true) return;
                File.WriteAllBytes(place.FileName, data);
                Say("The file has the names of your values and your presets, but no saves.");
            }));
        }

        void Import(Game game)
        {
            string file = Pick("Import an editor from a file", "Renpy Tools|*.json;*.rpy|*.*|*.*");
            if (file == null) return;
            Try(() =>
            {
                if (new FileInfo(file).Length > 4 << 20) throw new Exception("The file is too big.");
                Dictionary<string, object> editor = Editors.Parse(File.ReadAllBytes(file)), official = Editors.Official(game);
                Editors.Allow(game, editor);
                string name = editor.Text("name"), author = editor.Text("author"), made = editor.Text("package");
                bool code = editor.ContainsKey("code"), same = made == "pc." + game.Id || official != null && made == official.Text("package");
                // The phone's names say nothing about a game on a computer, so only the user knows whether they belong together.
                string about = (author == "" ? "" : Lang.T("By " + author + ".") + "\n\n")
                    + (made == "" ? Lang.T("The file does not say for which game it is. Look first whether it belongs to this one.") + "\n\n" : same ? "" : Lang.T("Look first whether this is the same game. The editor was made for: " + (editor.Text("game") == "" ? made : editor.Text("game"))) + "\n\n")
                    + (code ? Lang.T("Careful: this editor contains program code. It runs inside the game, can do anything the game can, and can damage your saves. Only use it if you trust the person who made it.") + "\n\n"
                            + Lang.T("Your saves are backed up first. If the game does not start any more, come back here and turn the editor off.")
                        : Lang.T("This editor is a list of values, without program code."));
                if (Ui.Sure(this, "Add " + name + "?", about, code ? "I trust it, add it" : "Add")) Job("Adding " + name + "…", () => Editors.Use(game, editor));
            });
        }

        /// <summary>Asks for an editor for a game that has none, once, or for something new in the editor it has.</summary>
        void Request(Game game)
        {
            if (Editors.Official(game) != null)
            {
                Card("Request a feature");
                Text("Is something missing in the editor of this game? Describe it, and it is sent to the app's page on GitHub.");
                Ask("feature", game, "Request a feature", "What should the editor be able to do?");
                return;
            }
            Card("Request an editor");
            string day = Requests.Sent("editor", game);
            if (day != null)
            {
                Text("You asked for an editor for this game on " + day + ". When there is one, \"Look for updates\" in the settings finds it.", Ui.LightGreen);
                return;
            }
            Text("Would you like an editor with buttons made for this game? You can ask for one, once for each game.");
            Ask("editor", game, "Request an editor", "Your notes, if you like. For example: more money, skip a day, open all places");
        }

        void Ask(string kind, Game game, string title, string hint)
        {
            string key = kind + (game == null ? "" : game.Id), before;
            Button(title, false, () =>
            {
                TextBox field = Ui.Field(notes.TryGetValue(key, out before) ? before : "", Requests.Notes);
                field.AcceptsReturn = true;
                field.TextWrapping = TextWrapping.Wrap;
                field.MinLines = 3;
                field.MaxLines = 8;
                AutomationProperties.SetName(field, Lang.T(hint));
                bool send = Ui.Ask(this, title, Lang.T(game == null ? "Your text is sent through ntfy.sh to this app's page on GitHub. Everyone can read it there, so write nothing personal."
                    : "The name and version of the game and your notes are sent through ntfy.sh to this app's page on GitHub. Everyone can read them there, so write nothing personal.")
                    + "\n\n" + Lang.T(hint), new[] { "Send" }, false, field) == 0;
                string text = notes[key] = field.Text.Trim();
                if (send) Job("Sending…", () =>
                {
                    Requests.Send(kind, game, text);
                    notes.Remove(key);
                    return "Sent. It shows up on the app's page within a few hours.";
                });
            });
        }

        void VoicesOf(Game game)
        {
            Card("Voices");
            Text("Reads the story aloud, with a voice for each character. The speech is made by a computer, on this computer: nothing is sent anywhere.");
            if (Voices.On(game))
            {
                Text(!game.IsRenpy ? "On. In this game the app does the speaking, so leave it open while you play." : "On. While someone talks, the game shows the buttons AUTO, VOICE and MORE. Under MORE you can choose another voice.", Ui.Text);
                if ((game.IsUnity || game.IsUnreal) && Editors.ToSend(game).Object("voices").List("lines").Length == 0)
                    Text("It finds the talk on the screen by itself. If it reads the wrong text or misses some, open EDIT in the game and correct it under Back.");
                if (!game.IsRenpy && Speech.Problem != null) Text(Speech.Problem, Ui.Warn);
                Button("Turn off voices", false, () => Job("Turning off the voices…", () =>
                {
                    Voices.TurnOff(game);
                    return !game.IsRenpy ? "Turned off." : "Turned off. The game notices the next time it starts.";
                }));
            }
            if (!Voices.Here(game))
            {
                Text("They need a download of " + Voices.Mb + " MB, once for all games.");
                Button("Download the voices", false, () =>
                {
                    if (Ui.Sure(this, "Download the voices?", Voices.Mb + " MB from this app's page on GitHub.", "Download")) Job("Downloading the voices…", () =>
                    {
                        Voices.Download(percent => Later(() => { if (working) Say("Downloading the voices: " + percent + "%"); }));
                        return "The voices are here. Now turn them on.";
                    });
                });
            }
            else if (!Voices.On(game))
            {
                if (Voices.Older(game)) Text("This game has an older voices file of its own. It is put aside when you turn these on.", Ui.Warn);
                Button("Turn on voices", false, () => Job("Turning on the voices…", () =>
                {
                    Voices.TurnOn(game);
                    return !game.IsRenpy ? "Turned on." : "Turned on. It starts the next time you open the game.";
                }));
            }
        }

        void ModsOf(Game game)
        {
            Card("Mods");
            Text("What was added to the game's folder later. If a game stops working, turn mods off one by one until it works again. Nothing is deleted.");
            foreach (Mods.Mod one in Mods.All(game))
            {
                Mods.Mod mod = one;
                if (mod.Blamed) Text("The last error of this game was in " + mod.Name + ".", Ui.Warn);
                Button((mod.On ? "Turn off " : "Turn on ") + mod.Name, false, () => Job(mod.On ? "Turning off…" : "Turning on…", () =>
                {
                    Mods.Turn(game, mod);
                    return (mod.On ? "Turned off." : "Turned on.") + " The game notices the next time it starts.";
                }));
            }
            Button("Choose a mod that is not listed", false, () =>
            {
                string file = Pick("Choose a mod that is not listed", "Ren'Py|*.rpy;*.rpyc;*.rpa");
                if (file != null) Try(() =>
                {
                    Mods.Choose(game, file);
                    Refresh();
                });
            });
        }

        // Saves -----------------------------------------------------------------------------------

        void SavesOf(Game game)
        {
            Card("Saves");
            Text("Backups stay on this computer, inside this app.");
            if (game.IsUnity) Text("Some Unity games keep a part of their progress in the settings of Windows instead of in files. That part is not in a backup.");
            Button("Back up now", false, () => Job("Backing up…", () => "Backed up: " + Saves.In(game, Saves.BackUp(game, "")).Count + (!game.IsRenpy ? " files." : " saves.")));
            List<string> backups = Saves.Backups(game);
            foreach (string backup in backups.Take(10))
            {
                string one = backup;
                Button(Lang.T(NameOf(one)) + "  ·  " + (new FileInfo(one).Length / 1048576.0).ToString("0.0") + " MB", false, () => Choose(game, one));
            }
            if (backups.Count > 10) Button("Older backups (" + (backups.Count - 10) + ")", false, () =>
            {
                int n = Ui.Ask(this, "Older backups", "", backups.Skip(10).Select(NameOf), true);
                if (n >= 0) Choose(game, backups[10 + n]);
            });
            if (game.IsRenpy) Button("Move saves to or from the phone", false, () => Phone(game));
            Button("Add a backup from a file", false, () =>
            {
                string file = Pick("Add a backup from a file", "Zip|*.zip");
                if (file != null) Job("Reading the file…", () =>
                {
                    Saves.Add(game, file);
                    return "The backup is in the list now.";
                });
            });
        }

        void Phone(Game game)
        {
            TextBox field = Ui.Field("", 30);
            if (Ui.Ask(this, "Move saves to or from the phone", "On your phone, open the page of this game in Renpy Tools and tap \"Move saves to or from the PC\". Then type the code from there. Both have to use the same Wi-Fi.", new[] { "Next" }, false, field) != 0) return;
            string code = field.Text;
            Job("Looking for the phone…", () =>
            {
                Tuple<string, long> there = Share.Look(code);
                Later(() => Move(game, code, there));
                return "";
            });
        }

        void Move(Game game, string code, Tuple<string, long> there)
        {
            var ways = new List<string> { "Send the saves of this PC to the phone" };
            if (there.Item2 > 0) ways.Insert(0, "Get the saves of the phone");
            int n = Ui.Ask(this, "The phone answers", Lang.T("On the phone, the page of this game is open: " + there.Item1) + "\n\n" + Lang.T("What arrives is only added to the list of backups. Nothing is replaced until you restore it."), ways, true);
            if (n < 0) return;
            if (n == 0 && ways.Count == 2) Job("Getting the saves…", () =>
            {
                string part = Path.Combine(App.Home, "from-the-phone.part");
                try
                {
                    Share.Get(code, part);
                    Saves.Add(game, part, " (from the phone)");
                }
                finally
                {
                    File.Delete(part);
                }
                return "The saves from the phone are in the list now. Tap them to restore them.";
            });
            else Job("Sending the saves…", () => Share.Put(code, Saves.BackUp(game, " (for the phone)")) + " saves are on the phone now. Restore them there.");
        }

        static string NameOf(string backup)
        {
            return System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(backup), @"(\d\d)\.(\d\d)\.\d\d", "$1:$2");
        }

        void Choose(Game game, string backup)
        {
            switch (Ui.Ask(this, NameOf(backup), "", new[] { "Restore one save", "Restore all saves", "Copy this backup to another place", "Delete this backup" }, true))
            {
                case 0:
                    Try(() =>
                    {
                        List<string> names = Saves.In(game, backup);
                        int n = Ui.Ask(this, "Which save?", "", names.Select(Saves.Title), true);
                        if (n >= 0) Restore(game, backup, names.GetRange(n, 1), Saves.Title(names[n]));
                    });
                    break;
                case 1:
                    Try(() =>
                    {
                        List<string> names = Saves.In(game, backup);
                        Restore(game, backup, names, "all " + names.Count + " saves");
                    });
                    break;
                case 2:
                    var place = new SaveFileDialog { FileName = game.Name + " " + Path.GetFileName(backup), Filter = "Zip|*.zip" };
                    if (place.ShowDialog(this) == true) Job("Copying…", () =>
                    {
                        File.Copy(backup, place.FileName, true);
                        return "Copied.";
                    });
                    break;
                case 3:
                    if (Ui.Sure(this, "Delete this backup?", Lang.T(NameOf(backup)) + "\n\n" + Lang.T("This cannot be undone."), "Delete")) Job("Deleting…", () =>
                    {
                        File.Delete(backup);
                        return "Deleted.";
                    });
                    break;
            }
        }

        void Restore(Game game, string backup, List<string> names, string what)
        {
            if (Ui.Sure(this, "Restore " + what + "?", "The saves in the game with the same place are replaced. The saves you have now are backed up first.", "Restore"))
                Job("Restoring…", () => Saves.Restore(game, backup, names));
        }
    }
}
