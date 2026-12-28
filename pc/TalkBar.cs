using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace RenpyTools
{
    /// <summary>
    /// The buttons while someone talks in a Unity or RPG Maker game: BACK, AUTO, VOICE and MORE. In a Ren'Py game, the
    /// scripts in the game show the same ones themselves.
    /// </summary>
    sealed class TalkBar : Window
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window, int index, int value);

        readonly StackPanel all = new StackPanel();
        Game game;
        Dictionary<string, object> line;
        bool more, asking;
        string drawn = "", problem = "";
        DateTime until;

        public TalkBar()
        {
            Title = "Renpy Tools talk";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            MaxWidth = 420;
            FlowDirection = Lang.Direction;
            Content = all;
            // A click must not take the keyboard and the mouse away from the game.
            SourceInitialized += (s, e) => SetWindowLong(new WindowInteropHelper(this).Handle, -20, GetWindowLong(new WindowInteropHelper(this).Handle, -20) | 0x08000000);
        }

        /// <summary>False when there is nothing to show for this game now.</summary>
        public bool Look(Game playing)
        {
            Dictionary<string, object> now = playing == null || playing.IsRenpy ? null : playing.Line;
            if (now == null) return false;
            game = playing;
            line = now;
            if (DateTime.UtcNow > until) problem = "";
            Draw();
            return all.Children.Count > 0;
        }

        void Draw()
        {
            bool voices = Voices.On(game), silent = game.KeptText("quiet") != "", auto = game.Auto;
            double[] how = game.VoiceOf(line.Text("who"));
            string look = string.Join("|", game.Folder, voices, silent, auto, more, line.Text("who"), line.Text("name"), line.Yes("spoken"), string.Join(" ", how), game.Reads(""), game.Reads(line.Text("who")), problem, Speech.Problem);
            if (look == drawn) return;
            drawn = look;
            all.Children.Clear();
            var row = new WrapPanel();
            if (game.Knows("back")) row.Children.Add(Button("BACK", false, GoBack));
            if (game.Knows("next")) row.Children.Add(Button("AUTO", auto, () => game.Keep("auto", auto ? null : "on", false)));
            if (voices)
            {
                row.Children.Add(Button("VOICE", !silent, () =>
                {
                    game.Keep("quiet", silent ? null : "on", false);
                    if (silent) game.SayAgain();
                    else Speech.Say(how, "");
                }));
                row.Children.Add(Button("MORE", more, () => more = !more));
            }
            if (row.Children.Count == 0) return;
            all.Children.Add(row);
            if (problem != "") all.Children.Add(Ui.Box(Ui.Words(problem, 13, Ui.Text), Ui.Back, 8, new Thickness(10, 6, 10, 6)));
            if (more && voices) all.Children.Add(More(how));
        }

        FrameworkElement More(double[] how)
        {
            string who = line.Text("who"), name = line.Text("name") != "" ? line.Text("name") : who;
            int[] about = Speech.About(how[0]);
            var rows = new StackPanel();
            rows.Children.Add(Ui.Words(name == "" ? "Narrator" : name, 15, Ui.Text, true));
            if (line.Yes("spoken")) rows.Children.Add(Ui.Words("The game speaks this line itself.", 12.5, Ui.Dim));
            bool aloud = game.Reads(who);
            Func<string, int, Action> step = (part, by) => () => game.Choose(who, Speech.Adjust(how, part, by));
            Action<UIElement[]> add = parts =>
            {
                var one = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                foreach (UIElement part in parts) one.Children.Add(part);
                rows.Children.Add(one);
            };
            if (who != "") add(new UIElement[] { Button("Read aloud", aloud, () => game.Read(who, !aloud)) });
            add(new UIElement[] { Button("Female", about[0] == 0, step("man", 0)), Button("Male", about[0] == 1, step("man", 1)) });
            add(new UIElement[] { Button("Younger", about[1] == 1, step("younger", 1)), Button("Older", about[1] == 0, step("younger", 0)) });
            foreach (string[] part in new[] { new[] { "voice", "Voice", (about[2] + 1) + " / " + about[3] }, new[] { "pitch", "Pitch", Math.Round(how[1] * 100) + "%" }, new[] { "speed", "Speed", Math.Round(how[2] * 100) + "%" } })
            {
                TextBlock title = Ui.Words(part[1], 13, Ui.Dim), value = Ui.Words(part[2], 14, Ui.Text);
                title.Width = 84;
                value.Width = 70;
                value.TextAlignment = TextAlignment.Center;
                Button less = Button("\u2212", false, step(part[0], -1)), plus = Button("+", false, step(part[0], 1));
                AutomationProperties.SetName(less, Lang.T(part[1]) + " \u2212");
                AutomationProperties.SetName(plus, Lang.T(part[1]) + " +");
                add(new UIElement[] { title, less, value, plus });
            }
            bool narrator = game.Reads("");
            add(new UIElement[] { Button("Hear again", false, game.SayAgain), Button("Reset", false, () => game.Choose(who, null)), Button("Narrator", narrator, () => game.Read("", !narrator)) });
            if (Speech.Problem != null) rows.Children.Add(Ui.Words(Speech.Problem, 12.5, Ui.Warn));
            return Ui.Box(rows, Ui.Back, 10, new Thickness(12));
        }

        Button Button(string label, bool on, Action action)
        {
            Button view = Ui.Button(label, on ? Ui.Green : Ui.Key, () =>
            {
                action();
                Draw();
            });
            view.Focusable = false;
            view.Opacity = 0.92;
            view.Margin = new Thickness(0, 0, 6, 6);
            return view;
        }

        void GoBack()
        {
            if (asking) return;
            asking = true;
            Game playing = game;
            ThreadPool.QueueUserWorkItem(o =>
            {
                string wrong = "";
                try
                {
                    playing.Ask("back", 1);
                }
                catch (Exception e)
                {
                    wrong = e.Message;
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    asking = false;
                    problem = wrong.Replace(playing.Name + ": ", "");
                    until = DateTime.UtcNow.AddSeconds(3);
                }));
            });
        }
    }
}
