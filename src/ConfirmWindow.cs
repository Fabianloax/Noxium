using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Noxium;

/// <summary>Small themed confirmation dialog used for destructive actions.</summary>
public class ConfirmWindow : Window
{
    bool _ok;

    public static bool Ask(Window owner, string title, string message, string okText, bool danger = true)
    {
        var w = new ConfirmWindow(title, message, okText, danger) { Owner = owner };
        return w.ShowDialog() == true && w._ok;
    }

    ConfirmWindow(string title, string message, string okText, bool danger)
    {
        Title = "Noxium";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = 460;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

        var ui = (FontFamily)Application.Current.FindResource("UiFont");
        var body = (FontFamily)Application.Current.FindResource("BodyFont");

        var card = new Border
        {
            Margin = new Thickness(22, 18, 22, 24),
            Width = 416,
            Background = ThemeManager.Get("Panel"),
            BorderBrush = ThemeManager.Get("BorderStrong"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(22, 20, 22, 18),
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Opacity = 0.18, Color = Colors.Black },
        };

        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = title,
            FontFamily = ui,
            FontWeight = FontWeights.SemiBold,
            FontSize = 17.5,
            TextWrapping = TextWrapping.Wrap,
            Foreground = ThemeManager.Get("Text"),
        });
        panel.Children.Add(new TextBlock
        {
            Text = message,
            FontFamily = body,
            FontSize = 13,
            LineHeight = 19.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 0),
            Foreground = ThemeManager.Get("Muted"),
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };

        var cancel = MakeButton("Cancel", false, false, ui, body);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => { _ok = false; Close(); };
        buttons.Children.Add(cancel);

        var ok = MakeButton(string.IsNullOrWhiteSpace(okText) ? "OK" : okText, true, danger, ui, body);
        ok.Margin = new Thickness(10, 0, 0, 0);
        ok.IsDefault = true;
        ok.Click += (_, _) => { _ok = true; Close(); };
        buttons.Children.Add(ok);

        panel.Children.Add(buttons);
        card.Child = panel;
        Content = card;

        card.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { _ok = false; Close(); e.Handled = true; }
            else if (e.Key == Key.Enter) { _ok = true; Close(); e.Handled = true; }
        };

        Loaded += (_, _) => { Motion.Rise(card, 10, 0.985, 210); try { ok.Focus(); } catch { } };
    }

    static Button MakeButton(string text, bool primary, bool danger, FontFamily ui, FontFamily body)
    {
        var b = new Button
        {
            Content = text,
            Height = 32,
            MinWidth = 88,
            Padding = new Thickness(14, 0, 14, 0),
            FontFamily = ui,
            FontWeight = FontWeights.SemiBold,
            FontSize = 12.5,
            Cursor = Cursors.Hand,
            FocusVisualStyle = null,
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Transparent,
        };
        Brush normal, hover, pressed, fg;
        if (primary && danger)
        {
            normal = ThemeManager.Get("Danger");
            hover = new SolidColorBrush(ThemeManager.IsDark ? Palette.Hex("#F6A49D") : Palette.Hex("#B3261E"));
            pressed = hover;
            fg = Brushes.White;
        }
        else if (primary)
        {
            normal = ThemeManager.Get("Accent");
            hover = ThemeManager.Get("AccentHover");
            pressed = ThemeManager.Get("Accent");
            fg = ThemeManager.Get("AccentText");
        }
        else
        {
            normal = Brushes.Transparent;
            hover = ThemeManager.Get("PanelHover");
            pressed = ThemeManager.Get("PanelActive");
            fg = ThemeManager.Get("Text");
            b.BorderBrush = ThemeManager.Get("Border");
        }
        b.Background = normal;
        b.Foreground = fg;

        var tpl = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "Bd");
        bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(BorderBrushProperty));
        bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(BorderThicknessProperty));
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        tpl.VisualTree = bd;
        var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter(Border.BackgroundProperty, hover, "Bd"));
        tpl.Triggers.Add(over);
        var down = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        down.Setters.Add(new Setter(Border.BackgroundProperty, pressed, "Bd"));
        down.Setters.Add(new Setter(UIElement.OpacityProperty, 0.86));
        tpl.Triggers.Add(down);
        b.Template = tpl;
        return b;
    }
}
