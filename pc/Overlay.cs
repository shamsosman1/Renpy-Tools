using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace RenpyTools
{
    /// <summary>The button over a game that is connected, and the panel it opens.</summary>
    sealed class Overlay
    {
        public static volatile bool PanelOpen;

        [StructLayout(LayoutKind.Sequential)]
        struct Rect
        {
            public int Left, Top, Right, Bottom;
            public int Width { get { return Right - Left; } }
            public int Height { get { return Bottom - Top; } }
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect at);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int how);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, int with, int key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
        const uint NoSize = 1, NoMove = 2, NoActivate = 0x10;
        static readonly IntPtr Topmost = new IntPtr(-1), Top = IntPtr.Zero;

        readonly Window main;
        readonly Window bubble;
        readonly TalkBar talk = new TalkBar();
        readonly TextBlock key = new TextBlock { Text = "F8", FontSize = 10, Foreground = Ui.Text, HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed };
        bool keyed;
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        EditorPanel panel;
        IntPtr game;
        /// <summary>Where the button is, as a part of the free space in the game's window.</summary>
        double x = Kept("bubble x", 0.98), y = Kept("bubble y", 0.35);
        bool held;

        public Overlay(Window main)
        {
            this.main = main;
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(new TextBlock { Text = "EDIT", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = Ui.Text, HorizontalAlignment = HorizontalAlignment.Center });
            words.Children.Add(key);
            var circle = new Border
            {
                CornerRadius = new CornerRadius(28), Background = Ui.Green, Opacity = 0.9, BorderBrush = Brushes.White, BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
                Child = words,
            };
            bubble = new Window
            {
                Title = "EDIT", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, Topmost = true, ShowActivated = false, Width = 56, Height = 56, Content = circle,
            };
            AutomationProperties.SetName(bubble, "EDIT");
            bubble.MouseLeftButtonDown += Press;
            HwndSource.FromHwnd(Handle(bubble)).AddHook(Hear);
            // The button lives as long as a game does, also when the user closes the app's window.
            main.Closing += (s, e) =>
            {
                if (!Needed()) return;
                e.Cancel = true;
                main.Hide();
            };
            main.Closed += (s, e) => Application.Current.Shutdown();
        }

        /// <summary>Until when a game that was just started may still connect.</summary>
        public static DateTime Expected;

        static bool Needed()
        {
            return Game.Active() != null || DateTime.UtcNow < Expected;
        }

        static double Kept(string key, double other)
        {
            object value = Settings.Get(key);
            return value == null ? other : Math.Max(0, Math.Min(1, Convert.ToDouble(value, CultureInfo.InvariantCulture)));
        }

        public void Start()
        {
            watch.Tick += (s, e) => Look();
            watch.Start();
        }

        /// <summary>
        /// F8 opens and closes the editor, for games that hold on to the mouse: Windows takes it away from them
        /// as soon as another window is in front. The key is only ours while a game or its editor is there.
        /// </summary>
        void Key(bool on)
        {
            if (on == keyed) return;
            if (on) keyed = RegisterHotKey(Handle(bubble), 1, 0x4000, 0x77);
            else
            {
                UnregisterHotKey(Handle(bubble), 1);
                keyed = false;
            }
            key.Visibility = keyed ? Visibility.Visible : Visibility.Collapsed;
        }

        IntPtr Hear(IntPtr window, int message, IntPtr what, IntPtr more, ref bool handled)
        {
            if (message != 0x312) return IntPtr.Zero;
            handled = true;
            if (panel != null) panel.Close();
            else Open();
            return IntPtr.Zero;
        }

        /// <summary>The button is only there while a game is in front, not over other programs.</summary>
        void Look()
        {
            if (held) return;
            if (!main.IsVisible && !Needed())
            {
                Application.Current.Shutdown();
                return;
            }
            Game playing = Game.Active();
            // The window in front is the surest one: a game can have a second window, or change its own.
            game = playing == null ? IntPtr.Zero : Front() == playing.Process ? InFront() : WindowOf(playing.Process);
            if (playing != null) Expected = DateTime.MinValue;
            if (panel != null)
            {
                talk.Hide();
                Key(playing != null && (Front() == playing.Process || panel.IsActive));
                if (playing == null) panel.Close();
                // A click on a game in full screen puts it above the panel, which would be lost there.
                else if (Front() == playing.Process) Raise(panel);
                return;
            }
            Rect at = new Rect();
            bool show = game != IntPtr.Zero && InFront() == game && !IsIconic(game) && GetWindowRect(game, out at);
            Key(show);
            if (!show)
            {
                bubble.Hide();
                talk.Hide();
                return;
            }
            bubble.Show();
            Put();
            if (talk.Look(playing))
            {
                talk.Show();
                // Where the voices' buttons are in Ren'Py games.
                SetWindowPos(Handle(talk), Topmost, at.Left + at.Width / 100, at.Top + at.Height * 12 / 100, 0, 0, NoSize | NoActivate);
                Raise(talk);
            }
            else talk.Hide();
            if (Test) Open();
        }

        /// <summary>
        /// For tests, on a desktop that nobody sees. There is no mouse, and no window is ever in front. So the
        /// game counts as the one in front, and the panel opens by itself.
        /// </summary>
        static readonly bool Test = Environment.GetEnvironmentVariable("RENPYTOOLS_TEST") != null;

        static IntPtr InFront()
        {
            IntPtr window = GetForegroundWindow();
            Game playing = Game.Active();
            return Test && window == IntPtr.Zero && playing != null ? WindowOf(playing.Process) : window;
        }

        /// <summary>The program whose window the user is in.</summary>
        public static int Front()
        {
            int id;
            GetWindowThreadProcessId(InFront(), out id);
            return id;
        }

        /// <summary>False when the program has no window yet.</summary>
        public static bool ToFront(int id)
        {
            IntPtr window = WindowOf(id);
            if (window == IntPtr.Zero) return false;
            if (IsIconic(window)) ShowWindow(window, 9);
            return SetForegroundWindow(window);
        }

        static IntPtr WindowOf(int id)
        {
            try
            {
                using (Process process = Process.GetProcessById(id)) return process.MainWindowHandle;
            }
            catch (ArgumentException)
            {
                return IntPtr.Zero;
            }
        }

        static IntPtr Handle(Window window)
        {
            return new WindowInteropHelper(window).EnsureHandle();
        }

        /// <summary>In real pixels, because screens can have different sizes of everything.</summary>
        void Put()
        {
            Rect at, own;
            if (!GetWindowRect(game, out at) || !GetWindowRect(Handle(bubble), out own)) return;
            SetWindowPos(Handle(bubble), Topmost, at.Left + (int)(x * (at.Width - own.Width)), at.Top + (int)(y * (at.Height - own.Height)), 0, 0, NoSize | NoActivate);
            Raise(bubble);
        }

        /// <summary>A game in full screen is a topmost window too, and lies above ours each time it comes to the front.</summary>
        static void Raise(Window window)
        {
            SetWindowPos(Handle(window), Top, 0, 0, 0, 0, NoSize | NoMove | NoActivate);
        }

        void Press(object sender, MouseButtonEventArgs e)
        {
            Rect before, after, at;
            GetWindowRect(Handle(bubble), out before);
            held = true;
            try
            {
                bubble.DragMove();  // comes back when the mouse button is let go
            }
            finally
            {
                held = false;
            }
            GetWindowRect(Handle(bubble), out after);
            if (Math.Abs(after.Left - before.Left) + Math.Abs(after.Top - before.Top) < 6) Open();
            else if (GetWindowRect(game, out at))
            {
                x = Part(after.Left - at.Left, at.Width - after.Width);
                y = Part(after.Top - at.Top, at.Height - after.Height);
                Settings.Set("bubble x", x);
                Settings.Set("bubble y", y);
                Put();
            }
        }

        static double Part(int place, int free)
        {
            return free <= 0 ? 0 : Math.Max(0, Math.Min(1, (double)place / free));
        }

        void Open()
        {
            Game playing = Game.Active();
            if (playing == null || panel != null) return;
            bubble.Hide();
            PanelOpen = true;
            panel = new EditorPanel(playing);
            Rect at;
            if (GetWindowRect(game, out at))
            {
                // First over the game, so that Windows uses the scale of that screen.
                SetWindowPos(Handle(panel), Topmost, at.Left, at.Top, 0, 0, NoSize | NoActivate);
                double scale = HwndSource.FromHwnd(Handle(panel)).CompositionTarget.TransformToDevice.M11;
                int width = (int)Math.Min(at.Width - 24, 760 * scale), height = (int)Math.Min(at.Height - 48, 620 * scale);
                SetWindowPos(Handle(panel), Topmost, at.Left + (at.Width - width) / 2, at.Top + (at.Height - height) / 2, width, height, NoActivate);
            }
            panel.Closed += (s, e) =>
            {
                panel = null;
                PanelOpen = false;
                if (game != IntPtr.Zero) SetForegroundWindow(game);
            };
            panel.Show();
            panel.Activate();
        }
    }

    /// <summary>
    /// Draws what the connector in the game describes, and tells it which button was pressed. It does
    /// not know what the rows mean, so every editor uses the same panel. The same as Panel.java.
    /// </summary>
    sealed class EditorPanel : Window
    {
        readonly Game game;
        readonly BlockingCollection<Action> work = new BlockingCollection<Action>();
        readonly DispatcherTimer again = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        readonly WrapPanel tabs = new WrapPanel();
        readonly StackPanel rows = new StackPanel();
        readonly StackPanel form = new StackPanel { Visibility = Visibility.Collapsed };
        readonly ScrollViewer scroll;
        readonly Border note = new Border { MinHeight = 20 };
        readonly Button undo;
        string drawn = "", tab = "";
        bool asking, closed;

        public EditorPanel(Game game)
        {
            this.game = game;
            Title = "Renpy Tools editor";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            ShowInTaskbar = false;
            Topmost = true;
            MinWidth = 320;
            MinHeight = 200;
            FlowDirection = Lang.Direction;

            var top = new DockPanel();
            Button shut = Ui.Button("✕", Ui.Key, Close, "Close the editor");
            undo = Ui.Button("Undo", Ui.Key, () => Press("undo"));
            foreach (Button button in new[] { shut, undo })
            {
                DockPanel.SetDock(button, Dock.Right);
                button.VerticalAlignment = VerticalAlignment.Top;
                button.Margin = new Thickness(6, 0, 0, 0);
                top.Children.Add(button);
            }
            top.Children.Add(tabs);
            var all = new DockPanel();
            DockPanel.SetDock(top, Dock.Top);
            all.Children.Add(top);
            DockPanel.SetDock(note, Dock.Bottom);
            AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Polite);
            all.Children.Add(note);
            scroll = Ui.Scroll(rows);
            scroll.Margin = new Thickness(0, 8, 0, 8);
            var middle = new Grid();
            middle.Children.Add(scroll);
            middle.Children.Add(form);
            all.Children.Add(middle);
            Border box = Ui.Box(all, Ui.Back, 14, new Thickness(12));
            box.BorderBrush = Ui.Key;
            box.BorderThickness = new Thickness(1);
            box.Opacity = 0.97;
            Content = box;

            // It can be moved by any place that is not a button.
            box.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                if (form.Visibility == Visibility.Visible) HideForm();
                else Close();
            };
            new Thread(() => { foreach (Action one in work.GetConsumingEnumerable()) one(); }) { IsBackground = true, Name = "panel" }.Start();
            again.Tick += (s, e) => Ask(null);
            Closed += (s, e) =>
            {
                closed = true;
                again.Stop();
                work.Add(() =>
                {
                    try
                    {
                        if (game.Connected) game.Ask("closed");
                    }
                    catch (Exception x)
                    {
                        App.Log("closed: " + x.Message);
                    }
                });
                work.CompleteAdding();
            };
            Ask(null);
        }

        void Say(string text)
        {
            note.Child = Ui.Words(text, 13, Ui.LightGreen);
        }

        // Asking the game ------------------------------------------------------------------

        void Press(params object[] action)
        {
            Ask(action);
        }

        void Ask(object[] action)
        {
            again.Stop();
            if (closed || asking && action == null) return;
            asking = true;
            work.Add(() =>
            {
                Dictionary<string, object> view = null;
                string problem = null;
                try
                {
                    view = (action == null ? game.Ask("panel") : game.Ask("panel", new object[] { action })) as Dictionary<string, object>;
                }
                catch (Exception e)
                {
                    problem = e.Message;
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    asking = false;
                    if (closed) return;
                    if (view != null) Draw(view);
                    if (problem != null) Say(problem);
                    if (view != null && view.Yes("close")) Close();
                    else again.Start();
                }));
            });
        }

        // Drawing ----------------------------------------------------------------------------

        void Draw(Dictionary<string, object> view)
        {
            string text = Json.Write(view);
            if (text == drawn) return;
            drawn = text;
            Say(view.Text("note"));
            undo.IsEnabled = view.Yes("undo");

            string now = "";
            tabs.Children.Clear();
            foreach (object[] one in view.List("tabs").OfType<object[]>())
            {
                string key = (string)one[0];
                bool on = (bool)one[2];
                if (on) now = key;
                Button button = Ui.Button((string)one[1], on ? Ui.Green : Ui.Key, () => Press("tab", key));
                button.Margin = new Thickness(0, 0, 6, 6);
                tabs.Children.Add(button);
            }
            if (now != tab) scroll.ScrollToTop();
            tab = now;
            rows.Children.Clear();
            foreach (Dictionary<string, object> row in view.List("rows").OfType<Dictionary<string, object>>())
            {
                FrameworkElement one = Row(row);
                one.Margin = new Thickness(0, 0, 4, 6);
                rows.Children.Add(one);
            }
        }

        FrameworkElement Row(Dictionary<string, object> row)
        {
            string kind = row.Text("kind"), label = row.Text("label"), sub = row.Text("sub"), value = row.Text("value");
            object[] buttons = row.List("buttons"), cells = row.List("cells"), entry = row.Get("entry") as object[];
            bool dim = kind == "dim", named = cells.Length == 0 && (label != "" || value != "");
            var line = new DockPanel();
            var whole = new StackPanel();
            whole.Children.Add(line);

            if (buttons.Length > 0)
            {
                var flow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                foreach (Dictionary<string, object> one in buttons.OfType<Dictionary<string, object>>()) flow.Children.Add(Button(label, one));
                // Many buttons get a line of their own.
                if (!named || buttons.Length > 4)
                {
                    flow.Margin = new Thickness(8, named ? 0 : 6, 0, 2);
                    whole.Children.Add(flow);
                }
                else
                {
                    flow.Margin = new Thickness(6, 6, 0, 0);
                    DockPanel.SetDock(flow, Dock.Right);
                    line.Children.Add(flow);
                }
            }
            if (named)
            {
                var words = new DockPanel();
                if (row.Text("picture") != "")
                {
                    var picture = new Image { Source = Picture(row.Text("picture")), Width = 120, Margin = new Thickness(0, 0, 12, 0) };
                    words.Children.Add(picture);
                }
                if (value != "")
                {
                    TextBlock shown = Ui.Words(value, 15, entry == null ? Ui.Text : Ui.LightGreen, true);
                    shown.MaxWidth = 240;
                    shown.Margin = new Thickness(10, 0, 0, 0);
                    DockPanel.SetDock(shown, Dock.Right);
                    words.Children.Add(shown);
                }
                var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                if (label != "") left.Children.Add(Ui.Words(label, dim ? 13 : 15, dim ? Ui.Dim : Ui.Text, kind == "head"));
                if (sub != "") left.Children.Add(Ui.Words(sub, 12.5, Ui.Dim));
                words.Children.Add(left);
                if (entry == null)
                {
                    words.Margin = new Thickness(12, 7, 12, 7);
                    line.Children.Add(words);
                }
                else
                {
                    Button type = Ui.Button("", Ui.Key, () => Type(label, sub, entry));
                    type.Content = words;
                    type.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    AutomationProperties.SetName(type, Lang.T(label) + ", " + Lang.T(value) + ", " + Lang.T("tap to change"));
                    line.Children.Add(type);
                }
                line.MinHeight = kind == "" ? 46 : 0;
            }
            if (cells.Length > 0)
            {
                var across = new Grid { Margin = new Thickness(12, 4, 12, 4) };
                // The name stands before the cells, so that the cells of all rows line up.
                across.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
                across.Children.Add(Ui.Words(label, 14, Ui.Text));
                for (int i = 0; i < cells.Length; i++)
                {
                    var cell = (object[])cells[i];
                    across.ColumnDefinitions.Add(new ColumnDefinition());
                    Border one = Ui.Box(Ui.Words((string)cell[0], 12, Ui.Text), (string)cell[0] == "" ? Brushes.Transparent : (bool)cell[1] ? Ui.Green : Ui.Key, 6, new Thickness(6, 4, 6, 4));
                    one.Margin = new Thickness(4, 0, 0, 0);
                    Grid.SetColumn(one, i + 1);
                    across.Children.Add(one);
                }
                whole.Children.Add(across);
            }
            return kind == "" ? Ui.Box(whole, Ui.Card, 8, new Thickness(0)) : (FrameworkElement)whole;
        }

        static ImageSource Picture(string base64)
        {
            return System.Windows.Media.Imaging.BitmapFrame.Create(new System.IO.MemoryStream(Convert.FromBase64String(base64)));
        }

        Button Button(string row, Dictionary<string, object> from)
        {
            string label = from.Text("label"), question = from.Text("ask");
            object[] action = from.List("do");
            Button view = Ui.Button(label, from.Yes("on") ? Ui.Green : Ui.Key, () =>
            {
                if (question == "") Press(action);
                else Sure(question, label, action);
            });
            AutomationProperties.SetName(view, row == "" ? Lang.T(label) : Lang.T(row) + ": " + Lang.T(label));
            view.IsEnabled = !from.Yes("off");
            view.Margin = new Thickness(0, 0, 6, 6);
            return view;
        }

        // Typing and questions, in place of the rows ---------------------------------------------

        void Type(string label, string sub, object[] entry)
        {
            TextBox field = Ui.Field(entry.Length > 1 && entry[1] != null ? entry[1].ToString() : "", 0);
            AutomationProperties.SetName(field, Lang.T(label));
            Action done = () =>
            {
                HideForm();
                Press(((object[])entry[0]).Concat(new object[] { field.Text }).ToArray());
            };
            field.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                done();
            };
            form.Children.Clear();
            form.Children.Add(Ui.Words(label, 16, Ui.Text, true));
            if (sub != "") form.Children.Add(Ui.Words(sub, 13, Ui.Dim));
            field.Margin = new Thickness(0, 10, 0, 10);
            form.Children.Add(field);
            Choose("OK", done);
            field.Focus();
        }

        void Sure(string question, string label, object[] action)
        {
            form.Children.Clear();
            form.Children.Add(Ui.Words(question, 16, Ui.Text));
            Choose(label, () =>
            {
                HideForm();
                Press(action);
            });
        }

        void Choose(string label, Action action)
        {
            var line = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (Button button in new[] { Ui.Button(label, Ui.Green, action), Ui.Button("Cancel", Ui.Key, HideForm) })
            {
                button.Margin = new Thickness(0, 0, 8, 0);
                line.Children.Add(button);
            }
            form.Children.Add(line);
            Say("");
            scroll.Visibility = Visibility.Collapsed;
            form.Visibility = Visibility.Visible;
            line.Children[0].Focus();
        }

        void HideForm()
        {
            form.Visibility = Visibility.Collapsed;
            scroll.Visibility = Visibility.Visible;
        }
    }
}
