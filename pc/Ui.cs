using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace RenpyTools
{
    /// <summary>The few pieces that all windows are made of. They look like the ones on the phone.</summary>
    static class Ui
    {
        public static readonly Brush Text = Color("#F2F4F7"), Dim = Color("#B4BCC8"), Green = Color("#1F7A4D"), LightGreen = Color("#9FE0BD"),
            Card = Color("#1D232D"), Key = Color("#2C3748"), Warn = Color("#FFC27A"), Back = Color("#141820");

        // Buttons with round corners that show the mouse and the keyboard, and slim dark scroll bars.
        const string Styles = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
          <Style TargetType='Button'>
            <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
            <Setter Property='Cursor' Value='Hand'/>
            <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
              <Border x:Name='box' Background='{TemplateBinding Background}' CornerRadius='8' BorderThickness='2' BorderBrush='Transparent' Padding='{TemplateBinding Padding}'>
                <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#50FFFFFF'/></Trigger>
                <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#9FE0BD'/></Trigger>
                <Trigger Property='IsPressed' Value='True'><Setter TargetName='box' Property='Opacity' Value='0.7'/></Trigger>
                <Trigger Property='IsEnabled' Value='False'><Setter TargetName='box' Property='Opacity' Value='0.4'/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate></Setter.Value></Setter>
          </Style>
          <Style TargetType='ScrollBar'>
            <Setter Property='Width' Value='10'/>
            <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
              <Track x:Name='PART_Track' IsDirectionReversed='True'>
                <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#50FFFFFF' CornerRadius='4' Margin='2,0'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
              </Track>
            </ControlTemplate></Setter.Value></Setter>
          </Style>
        </ResourceDictionary>";

        static Brush Color(string hex)
        {
            var brush = (Brush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();
            return brush;
        }

        public static void Setup(Application app)
        {
            app.Resources = (ResourceDictionary)XamlReader.Parse(Styles);
        }

        public static TextBlock Words(string text, double size, Brush color, bool bold = false)
        {
            string shown = Lang.T(text);
            var view = new TextBlock { Text = shown, FontSize = size, Foreground = color, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            if (bold) view.FontWeight = FontWeights.SemiBold;
            // Or "+100" would read "100+".
            if (Lang.Rtl && !shown.Any(char.IsLetter))
            {
                view.FlowDirection = FlowDirection.LeftToRight;
                view.TextAlignment = TextAlignment.Right;
            }
            return view;
        }

        public static Button Button(string label, Brush color, Action action, string name = null)
        {
            TextBlock words = Words(label, 14, Text);
            words.TextAlignment = TextAlignment.Center;
            var view = new Button { Content = words, Background = color, Padding = new Thickness(12, 6, 12, 6), MinHeight = 38, MinWidth = 44, Focusable = true };
            AutomationProperties.SetName(view, Lang.T(name ?? label));
            view.Click += (s, e) =>
            {
                e.Handled = true;  // or the button around this one, if there is one, is pressed as well
                action();
            };
            return view;
        }

        public static Border Box(UIElement inside, Brush color, double radius, Thickness pad)
        {
            return new Border { Child = inside, Background = color, CornerRadius = new CornerRadius(radius), Padding = pad };
        }

        /// <summary>A part that scrolls. By itself, Windows moves it one big step for each message of the
        /// mouse, and fine wheels and touchpads send many small ones: so it flew.</summary>
        public static ScrollViewer Scroll(UIElement inside)
        {
            var view = new ScrollViewer { Content = inside, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            view.PreviewMouseWheel += (s, e) =>
            {
                e.Handled = true;
                view.ScrollToVerticalOffset(view.VerticalOffset - e.Delta / 120.0 * 48);
                view.UpdateLayout();  // or the next message starts from the old place
            };
            return view;
        }

        public static TextBox Field(string text, int most)
        {
            var field = new TextBox { Text = text, FontSize = 16, Foreground = Text, Background = Key, CaretBrush = Text, BorderBrush = LightGreen, BorderThickness = new Thickness(1), Padding = new Thickness(8, 6, 8, 6), MaxLength = most };
            field.SelectAll();
            return field;
        }

        /// <summary>
        /// Shows a question over a window and waits. Returns the number of the button, or -1. The
        /// buttons stand below each other when `list` says so, for choices from a list.
        /// </summary>
        public static int Ask(Window owner, string title, string message, IEnumerable<string> buttons, bool list = false, TextBox field = null)
        {
            int answer = -1;
            var window = new Window
            {
                Owner = owner, Title = "Renpy Tools", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, AllowsTransparency = true, Background = Brushes.Transparent,
                SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner, FlowDirection = Lang.Direction, Topmost = owner.Topmost,
            };
            var all = new StackPanel { Width = 440 };
            all.Children.Add(Words(title, 18, Text, true));
            if (message != "") all.Children.Add(new TextBlock { Text = Lang.T(message), FontSize = 14, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
            if (field != null)
            {
                field.Margin = new Thickness(0, 12, 0, 0);
                all.Children.Add(field);
            }
            Panel line = list ? (Panel)new StackPanel() : new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            line.Margin = new Thickness(0, 14, 0, 0);
            int n = 0;
            foreach (string label in buttons)
            {
                int number = n++;
                Button button = Button(label, number == 0 && !list ? Green : Key, () =>
                {
                    answer = number;
                    window.Close();
                });
                button.Margin = list ? new Thickness(0, 0, 0, 6) : new Thickness(8, 0, 0, 0);
                line.Children.Add(button);
            }
            Button cancel = Button("Cancel", list ? Back : Key, window.Close);
            cancel.IsCancel = true;
            cancel.Margin = new Thickness(list ? 0 : 8, 0, 0, 0);
            line.Children.Add(cancel);
            ScrollViewer lines = Scroll(line);
            lines.MaxHeight = 420;
            all.Children.Add(lines);
            Border box = Box(all, Card, 12, new Thickness(20));
            box.BorderBrush = Key;
            box.BorderThickness = new Thickness(1);
            window.Content = box;
            window.Loaded += (s, e) =>
            {
                if (field != null) field.Focus();
                else line.Children[0].Focus();
            };
            window.ShowDialog();
            return answer;
        }

        public static bool Sure(Window owner, string title, string message, string yes)
        {
            return Ask(owner, title, message, new[] { yes }) == 0;
        }
    }
}
